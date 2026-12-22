using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DesktopSwitcher;

record UpdateInfo(Version Version, string ExeUrl, string HashUrl);

// Finds, downloads and installs new versions from the GitHub releases page.
//
// Installing: a running exe can't be swapped safely (a single-file app keeps reading from its own file), so the
// downloaded copy does it. The app starts it with "--replace <exe>" and exits; the copy waits for that, puts itself
// in place of the old exe and starts it again.
static class Updater
{
    public const string RepoUrl = "https://github.com/amogh12/Desktop-Switcher";
    public const string ReleasesUrl = RepoUrl + "/releases/latest";
    const string ApiUrl = "https://api.github.com/repos/amogh12/Desktop-Switcher/releases/latest";
    const string DownloadPrefix = RepoUrl + "/releases/download/";
    const string ExeName = "DesktopSwitcher.exe";
    const long MaxBytes = 400L * 1024 * 1024;

    public static readonly Version Current = ThreePart(typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0));

    static string ExePath => Environment.ProcessPath ?? "";
    static string Dir => Path.GetDirectoryName(ExePath) ?? "";
    static string PendingPath => Path.Combine(Dir, "DesktopSwitcher.update.exe");   // downloaded and checked, waiting to be installed
    static string PartPath => Path.Combine(Dir, "DesktopSwitcher.update.part");     // download in progress

    static readonly Lazy<HttpClient> http = new(() =>
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };   // each request has its own time limit
        c.DefaultRequestHeaders.UserAgent.ParseAdd("DesktopSwitcher/" + Current);   // GitHub requires a name here
        return c;
    });

    static Version ThreePart(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    // ---------- finding and downloading ----------

    // The newest full release, or null if there is none that can be installed.
    public static async Task<UpdateInfo?> GetLatestAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var response = await http.Value.GetAsync(ApiUrl, limit.Token);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(limit.Token));

        var tag = Regex.Match(doc.RootElement.GetProperty("tag_name").GetString() ?? "", @"^v?(\d+\.\d+\.\d+)$");
        if (!tag.Success || !Version.TryParse(tag.Groups[1].Value, out var version)) return null;

        string? exe = null, hash = null;
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var name = asset.GetProperty("name").GetString();
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (!url.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase)) continue;   // only files from this project
            if (name == ExeName) exe = url;
            if (name == ExeName + ".sha256") hash = url;
        }
        return exe == null || hash == null ? null : new UpdateInfo(version, exe, hash);
    }

    // Downloads the update next to the app and checks it. Throws if anything is wrong; the current version stays untouched.
    public static async Task DownloadAsync(UpdateInfo info)
    {
        try
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(15));
            await using (var file = new FileStream(PartPath, FileMode.Create, FileAccess.Write, FileShare.None))   // first: fails early if the folder is locked
            {
                string expected = (await http.Value.GetStringAsync(info.HashUrl, limit.Token)).Trim();
                if (!Regex.IsMatch(expected, "^[0-9A-Fa-f]{64}$")) throw new InvalidDataException("the checksum on the release page is not valid");

                using var response = await http.Value.GetAsync(info.ExeUrl, HttpCompletionOption.ResponseHeadersRead, limit.Token);
                response.EnsureSuccessStatusCode();
                await using var body = await response.Content.ReadAsStreamAsync(limit.Token);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[128 * 1024];
                long total = 0;
                int n;
                while ((n = await body.ReadAsync(buffer, limit.Token)) > 0)
                {
                    total += n;
                    if (total > MaxBytes) throw new InvalidDataException("the download is far larger than expected");
                    sha.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), limit.Token);
                }
                if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("the download does not match its checksum");
            }
            if (VersionOf(PartPath) != info.Version) throw new InvalidDataException("the file is not the version the release page says");
            File.Move(PartPath, PendingPath, true);
        }
        catch
        {
            TryDelete(PartPath);
            throw;
        }
    }

    // ---------- installing ----------

    static Version? VersionOf(string path)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            return new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
        }
        catch { return null; }
    }

    public static bool HasPending => File.Exists(PendingPath) && VersionOf(PendingPath) is Version v && v > Current;

    // Starts the downloaded copy, which waits for this app to exit. The caller must exit right after this.
    public static void StartInstall()
    {
        var start = new ProcessStartInfo(PendingPath) { UseShellExecute = false, WorkingDirectory = Dir };
        start.ArgumentList.Add("--replace");
        start.ArgumentList.Add(ExePath);
        using var p = Process.Start(start);
    }

    // Runs inside the downloaded copy.
    public static void Replace(string target)
    {
        target = Path.GetFullPath(target);
        if (!string.Equals(Path.GetDirectoryName(target), Dir, StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) return;

        bool ok = false;
        using (var mutex = new Mutex(false, Program.MutexName))
        {
            if (!Program.WaitFor(mutex, 30000)) return;   // the app is still running: leave everything as it is
            string fresh = target + ".new", old = target + ".old";
            for (int i = 0; i < 20 && !ok; i++)
            {
                try
                {
                    File.Copy(ExePath, fresh, true);
                    File.Replace(fresh, target, old, true);
                    ok = true;
                }
                catch (Exception ex)   // the old process can hold its file for a moment after it ends
                {
                    Log.Error("Installing the update", ex);
                    Thread.Sleep(500);
                }
            }
            if (!ok) TryDelete(fresh);
            mutex.ReleaseMutex();
        }
        using var p = Process.Start(new ProcessStartInfo(target, ok ? "--updated" : "--update-failed") { UseShellExecute = false, WorkingDirectory = Dir });
    }

    // Removes what an update leaves behind. A downloaded update that is still waiting is kept.
    public static void CleanUp(bool dropPending)
    {
        TryDelete(PartPath);
        TryDelete(ExePath + ".old");
        TryDelete(ExePath + ".new");
        if (dropPending || !HasPending) TryDelete(PendingPath);
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }   // tried again at the next start
    }

    public static void OpenPage(string url)
    {
        try { using var p = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Error("Opening " + url, ex); }
    }
}

// Decides when to check and keeps track of what was found. Everything here runs on the UI thread.
class UpdateManager : IDisposable
{
    public const int Tell = 0, Automatic = 1, Off = 2;   // Settings.UpdateMode

    readonly Settings settings;
    readonly Action quit;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 30_000 };   // first look 30 s after the start, then every hour
    UpdatePrompt? prompt;

    public event Action? Changed;
    public UpdateInfo? Available { get; private set; }
    public bool Ready { get; private set; }      // downloaded, will be installed at the next start
    public bool Busy { get; private set; }
    public string Status { get; private set; } = "";

    public UpdateManager(Settings settings, Action quit)
    {
        this.settings = settings; this.quit = quit;
        timer.Tick += async (_, _) =>
        {
            timer.Interval = 3_600_000;
            if (settings.UpdateMode == Off || Busy || Ready) return;
            var since = DateTime.UtcNow - (settings.LastUpdateCheck ?? DateTime.MinValue);
            if (since >= TimeSpan.Zero && since < TimeSpan.FromHours(24)) return;
            await CheckAsync(false);
        };
        timer.Start();
    }

    void Set(string status, bool busy = false)
    {
        Status = status; Busy = busy;
        Changed?.Invoke();
    }

    public async Task CheckAsync(bool byHand)
    {
        if (Busy || Ready) return;
        Set("Checking...", busy: true);
        try
        {
            var latest = await Updater.GetLatestAsync();
            settings.LastUpdateCheck = DateTime.UtcNow;
            settings.Save();
            Available = latest != null && latest.Version > Updater.Current ? latest : null;
            Set(Available == null ? "You have the latest version." : $"Version {Available.Version} is available.");
        }
        catch (Exception ex)
        {
            Log.Error("Checking for updates", ex);
            Set("Could not check for updates. Are you online?");
            return;
        }

        if (Available == null || byHand) return;
        if (settings.UpdateMode == Automatic && await DownloadAsync()) return;
        if (settings.UpdateMode == Off || settings.UpdateSnoozedUntil > DateTime.UtcNow) return;
        ShowPrompt(Available);
    }

    async Task<bool> DownloadAsync()
    {
        if (Ready) return true;
        if (Busy || Available == null) return false;
        var info = Available;
        Set($"Downloading version {info.Version}...", busy: true);
        try
        {
            await Updater.DownloadAsync(info);
            Ready = true;
            Set($"Version {info.Version} is ready. It will be installed the next time the app starts.");
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Error("Downloading the update", ex);
            Set("Windows does not let the app change its own folder. Download the new version from GitHub instead.");
        }
        catch (Exception ex)
        {
            Log.Error("Downloading the update", ex);
            string why = ex is InvalidDataException ? ex.Message : "the download was interrupted";
            Set($"Update failed: {why}. Your current version still works.");
        }
        return false;
    }

    // "Update now": download if needed, then restart into the new version.
    public async Task UpdateNowAsync()
    {
        if (Busy) return;
        if (!await DownloadAsync())
        {
            Updater.OpenPage(Updater.ReleasesUrl);
            return;
        }
        try { Updater.StartInstall(); }
        catch (Exception ex)
        {
            Log.Error("Starting the update", ex);
            Ready = false;
            Set("Windows blocked the update. Download the new version from GitHub instead.");
            Updater.OpenPage(Updater.ReleasesUrl);
            return;
        }
        quit();
    }

    void ShowPrompt(UpdateInfo info)
    {
        if (prompt != null && !prompt.IsDisposed) return;
        prompt = new UpdatePrompt(info.Version, async () => await UpdateNowAsync(), () =>
        {
            settings.UpdateSnoozedUntil = DateTime.UtcNow.AddDays(7);
            settings.Save();
        });
        prompt.Show();
    }

    public void Dispose()
    {
        timer.Dispose();
        prompt?.Close();
    }
}

// Small window in the corner of the main screen. It does not take keyboard focus.
class UpdatePrompt : Form
{
    public UpdatePrompt(Version version, Action update, Action later)
    {
        Theme.Refresh();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9F);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Text = "Desktop Switcher update";
        BackColor = Theme.Card; ForeColor = Theme.Text;
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var box = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 14, 16, 12)
        };
        box.Controls.Add(new Label { Text = $"Desktop Switcher {version} is available", Font = new Font("Segoe UI", 10.5F, FontStyle.Bold), AutoSize = true, Margin = new Padding(0) });
        box.Controls.Add(new Label
        {
            Text = "Updating restarts the app and brings all windows back to desktop 1.",
            ForeColor = Theme.Muted, AutoSize = true, MaximumSize = new Size(320, 0), Margin = new Padding(0, 4, 0, 10)
        });
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        row.Controls.Add(MakeButton("Update now", true, () => { Close(); update(); }));
        row.Controls.Add(MakeButton("What's new", false, () => Updater.OpenPage(Updater.ReleasesUrl)));
        row.Controls.Add(MakeButton("In a week", false, () => { later(); Close(); }));
        box.Controls.Add(row);
        Controls.Add(box);
    }

    static Button MakeButton(string text, bool main, Action click)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(84, 30),
            Padding = new Padding(6, 1, 6, 1), Margin = new Padding(0, 0, 8, 0), FlatStyle = FlatStyle.Flat,
            BackColor = main ? Theme.Accent : Theme.Button, ForeColor = main ? Color.White : Theme.Text
        };
        b.FlatAppearance.BorderColor = main ? Theme.Accent : Theme.Line;
        b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = main ? Theme.Accent : Theme.Hover;
        b.Click += (_, _) => click();
        return b;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; }   // NOACTIVATE | TOOLWINDOW
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        int round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        var area = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
    }
}
