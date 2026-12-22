using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace DesktopSwitcher;

class Badge : Form
{
    public readonly Label Lbl = new();
    public Badge(bool big = false)
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual; BackColor = Color.FromArgb(30, 30, 30);
        Opacity = big ? 0.9 : 0.75; Size = big ? new Size(280, 100) : new Size(34, 24);
        Lbl.Dock = DockStyle.Fill; Lbl.ForeColor = Color.White; Lbl.TextAlign = ContentAlignment.MiddleCenter;
        Lbl.Font = new Font("Segoe UI", big ? 28 : 10, FontStyle.Bold);
        Controls.Add(Lbl);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x20; return cp; } // NOACTIVATE | TOOLWINDOW | TRANSPARENT
    }
}

// Where one window was, so it can be put back when its monitor returns.
class Placed
{
    public IntPtr H;
    public uint Pid;
    public string Cls = "", Mon = "";
    public int Desk, State;                  // State: 0 = normal, 1 = minimized, 2 = maximized
    public Native.RECT Rect, Normal;
}

class SavedLayout
{
    public Dictionary<string, int> Cur = new();
    public List<Placed> Windows = new();
}

class Switcher : Form
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_NOREPEAT = 0x4000;
    const int JumpId = 100, SendId = 200;                            // hotkey ids: 101-109 go to desktop N, 201-209 send window to N

    readonly Settings settings = Settings.Load();
    readonly Dictionary<string, int> cur = new();                    // monitor key -> desktop
    readonly Dictionary<(string, int), List<IntPtr>> store = new();  // (monitor key, desk) -> hidden windows
    readonly HashSet<IntPtr> pinned = new();                         // windows shown on every desktop
    readonly List<Badge> badges = new();
    readonly NotifyIcon tray = new();
    readonly Badge tip = new(true);
    readonly System.Windows.Forms.Timer tipTimer = new() { Interval = 900 };
    readonly uint myPid = (uint)Environment.ProcessId;
    Native.HookProc? hookProc;
    IntPtr hook = IntPtr.Zero;
    Action<uint, uint>? capture;       // recording a shortcut (settings window)
    Action<int>? captureKey;           // recording the double-tap key (settings window)
    readonly List<Badge> flashBadges = new();
    readonly System.Windows.Forms.Timer flashTimer = new() { Interval = 1100 };
    bool tapHeld, tapDirty;
    long tapDownAt, lastTapAt;
    SettingsForm? settingsForm;
    Overview? overview;
    public UpdateManager Updates { get; }
    readonly Dictionary<string, SavedLayout> layouts = new();             // monitor setup -> where its windows were
    string setup = Monitors.Signature();                             // the monitors connected right now
    bool displayPending;                                             // monitors changed, waiting for Windows to settle
    readonly System.Windows.Forms.Timer displayTimer = new() { Interval = 1500 };
    readonly System.Windows.Forms.Timer snapshotTimer = new() { Interval = 4000 };

    public Dictionary<string, HotkeySpec>? Applied { get; private set; }

    public Switcher()
    {
        ShowInTaskbar = false; WindowState = FormWindowState.Minimized; Opacity = 0;
        Updates = new UpdateManager(settings, Close);

        var menu = new ContextMenuStrip();
        var open = menu.Items.Add("Settings...", null, (_, _) => ShowSettings());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add("Overview", null, (_, _) => ToggleOverview());
        menu.Items.Add("Open log file", null, (_, _) => { if (!Log.Open()) Tip("No problems logged yet"); });
        menu.Items.Add("Restore all hidden windows", null, (_, _) => ResetDesktops());
        menu.Items.Add(new ToolStripSeparator());
        var update = new ToolStripMenuItem("Update", null, async (_, _) => await Updates.UpdateNowAsync()) { Visible = false };
        menu.Items.Add(update);
        Updates.Changed += () =>
        {
            update.Visible = Updates.Available != null;
            update.Enabled = !Updates.Busy;
            update.Text = Updates.Ready ? "Restart to update" : $"Update to version {Updates.Available?.Version}";
        };
        menu.Items.Add("Exit", null, (_, _) => Close());
        tray.Icon = AppIcon.Load(SystemInformation.SmallIconSize);
        tray.Text = "Desktop Switcher";
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        tray.Visible = true;

        tip.Lbl.Font = new Font("Segoe UI", 14);
        tipTimer.Tick += (_, _) => { tipTimer.Stop(); tip.Hide(); };
        flashTimer.Tick += (_, _) => { flashTimer.Stop(); ClearFlash(); };
        displayTimer.Tick += (_, _) =>
        {
            displayTimer.Stop();
            displayPending = false;
            try { ApplyMonitorChange(); } catch (Exception ex) { Log.Error("Handling a monitor change", ex); }
        };
        snapshotTimer.Tick += (_, _) => TakeSnapshot();

        CreateHandle();   // form is never shown, so create the window handle explicitly (needed for hotkeys)
    }

    // ---------- startup / shutdown ----------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RecoverStaleWindows();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        UpdateHook();

        snapshotTimer.Start();

        List<(Act act, string msg)> errs;
        if (settings.Hotkeys == null)
        {
            // first run: pick the first default combo set that Windows lets us register
            uint[] candidates = { Hk.WIN | Hk.ALT, Hk.WIN | Hk.CTRL | Hk.ALT };
            errs = new();
            bool found = false;
            foreach (var mods in candidates)
            {
                var map = Hk.Defaults(mods);
                errs = ApplyHotkeys(map);
                if (errs.Count == 0) { settings.Hotkeys = map; found = true; break; }
            }
            if (!found) { settings.Hotkeys = Hk.Defaults(candidates[0]); errs = ApplyHotkeys(settings.Hotkeys); }
            settings.Save();
        }
        else errs = ApplyHotkeys(settings.Hotkeys);

        var problems = errs.Select(x => x.msg).ToList();
        if (settings.NumberMods == null) ChooseNumberKeys();
        else if (ApplyNumberKeys() is string numberProblem) problems.Add(numberProblem);

        if (problems.Count > 0)
        {
            string text = "Some shortcuts could not be registered:\n" + string.Join("\n", problems) + "\nPlease choose different ones.";
            BeginInvoke(() => ShowSettings(text));
        }
        else
        {
            BeginInvoke(() =>
            {
                var h = settings.Hotkeys!;
                string F(Act a) => h.TryGetValue(a.ToString(), out var v) ? Hk.Format(v) : "(none)";
                Tip($"{Program.StartNote ?? "Desktop Switcher is running"}\nSwitch: {F(Act.SwitchLeft)} / {F(Act.SwitchRight)}\nOverview: {F(Act.Overview)}\nClick the tray icon for settings", 5000);
                RefreshBadges();
            });
        }
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        for (int i = 1; i <= 6; i++) Native.UnregisterHotKey(Handle, i);
        ClearNumberKeys();
        snapshotTimer.Stop(); displayTimer.Stop();
        CloseOverview();
        Updates.Dispose();
        RemoveHook();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        RestoreAll();
        try { File.Delete(Paths.State); } catch { }
        foreach (var b in badges) b.Close();
        ClearFlash();
        settingsForm?.Close();
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    // Windows raises several of these per change and moves windows around meanwhile, so wait until it is quiet.
    void OnDisplayChanged(object? s, EventArgs e) => BeginInvoke(() =>
    {
        displayPending = true;
        CloseOverview();
        displayTimer.Stop(); displayTimer.Start();
    });

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            try
            {
                int id = m.WParam.ToInt32();
                if (id != (int)Act.Overview) CloseOverview();
                if (id > SendId && id <= SendId + Settings.MaxCount) SendActive(id - SendId);
                else if (id > JumpId && id <= JumpId + Settings.MaxCount) SwitchTo(CursorMonitor(), id - JumpId);
                else switch ((Act)id)
                {
                    case Act.Overview: ToggleOverview(); break;
                    case Act.SwitchLeft: Switch(-1); break;
                    case Act.SwitchRight: Switch(1); break;
                    case Act.MoveLeft: MoveActive(-1); break;
                    case Act.MoveRight: MoveActive(1); break;
                    case Act.Pin: TogglePin(); break;
                }
            }
            catch (Exception ex) { Log.Error("Handling a shortcut", ex); }
        }
        base.WndProc(ref m);
    }

    // ---------- settings window ----------

    public void ShowSettings(string? message = null)
    {
        if (settingsForm == null || settingsForm.IsDisposed)
        {
            Theme.Refresh();
            settingsForm = new SettingsForm(this, settings);
            settingsForm.FormClosed += (_, _) => settingsForm = null;
        }
        if (message != null) settingsForm.ShowMessage(message, true);
        settingsForm.Show();
        if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
        settingsForm.Activate();
    }

    public void BeginCapture(Action<uint, uint> cb) { capture = cb; UpdateHook(); }
    public void BeginCaptureKey(Action<int> cb) { captureKey = cb; UpdateHook(); }
    public void EndCapture() { capture = null; captureKey = null; UpdateHook(); }

    // Registers the given shortcuts (replacing the current ones). Returns the ones Windows refused.
    public List<(Act act, string msg)> ApplyHotkeys(Dictionary<string, HotkeySpec> map)
    {
        for (int i = 1; i <= 6; i++) Native.UnregisterHotKey(Handle, i);
        var errs = new List<(Act, string)>();
        foreach (var kv in map)
        {
            if (!Enum.TryParse<Act>(kv.Key, out var act)) continue;
            if (!Native.RegisterHotKey(Handle, (int)act, kv.Value.Mods | MOD_NOREPEAT, kv.Value.Vk))
                errs.Add((act, $"\"{Hk.Name(act)}\": {Hk.Format(kv.Value)} is already in use by Windows or another app."));
        }
        Applied = map;
        return errs;
    }

    public void ClearNumberKeys()
    {
        for (int n = 1; n <= Settings.MaxCount; n++)
        {
            Native.UnregisterHotKey(Handle, JumpId + n);
            Native.UnregisterHotKey(Handle, SendId + n);
        }
    }

    // Registers "go to desktop N" and, with Shift, "send window to desktop N". Returns a message if some were refused.
    public string? ApplyNumberKeys()
    {
        ClearNumberKeys();
        uint mods = settings.NumberMods ?? 0;
        if (mods == 0) return null;
        var refused = new List<string>();
        for (int n = 1; n <= settings.MaxDesktops; n++)
            foreach (var (id, m) in new[] { (JumpId + n, mods), (SendId + n, mods | Hk.SHIFT) })
                if (!Native.RegisterHotKey(Handle, id, m | MOD_NOREPEAT, (uint)(0x30 + n)))
                    refused.Add(Hk.Format(new HotkeySpec { Mods = m, Vk = (uint)(0x30 + n) }));
        return refused.Count == 0 ? null : $"Already in use by Windows or another app: {string.Join(", ", refused)}. The other number keys work.";
    }

    // First start: use the first set of number keys that is completely free.
    void ChooseNumberKeys()
    {
        uint full = Hk.WIN | Hk.CTRL | Hk.ALT, simple = Hk.CTRL | Hk.ALT;
        foreach (var mods in Hk.AltGrUsesNumbers() ? new[] { full } : new[] { simple, full })
        {
            if (settings.Hotkeys!.Values.Any(h => h != null && Hk.IsNumberKey(h, mods))) continue;
            settings.NumberMods = mods;
            if (ApplyNumberKeys() == null) { settings.Save(); return; }
        }
        settings.NumberMods = 0;
        ClearNumberKeys();
        settings.Save();
        Log.Info("No free set of number shortcuts was found; they are off.");
    }

    public void SettingsChanged()
    {
        FoldRemovedDesktops();
        ApplyNumberKeys();
        if (!settings.RememberLayouts) layouts.Clear();
        TakeSnapshot();
        RefreshBadges();
        UpdateHook();
    }

    // After lowering the number of desktops: windows on removed desktops move to the last remaining one.
    void FoldRemovedDesktops()
    {
        int max = settings.MaxDesktops;
        foreach (var key in store.Keys.Where(k => k.Item2 > max).OrderBy(k => k.Item2).ToList())
        {
            if (!store.TryGetValue((key.Item1, max), out var last)) store[(key.Item1, max)] = last = new List<IntPtr>();
            last.AddRange(store[key]);
            store.Remove(key);
        }
        foreach (var mon in cur.Keys.ToList()) if (cur[mon] > max) cur[mon] = max;
        foreach (var kv in store.Where(k => k.Key.Item2 == Cur(k.Key.Item1)))
        {
            foreach (var h in kv.Value) Reveal(h);
            kv.Value.Clear();
        }
        Save();
    }

    public void ResetDesktops()
    {
        RestoreAll(); store.Clear(); cur.Clear(); layouts.Clear();
        Save(); RefreshBadges();
    }

    // ---------- keyboard hook: double-tap and shortcut capture ----------

    // The keyboard hook is only active while something needs it: flash mode, or recording a key.
    void UpdateHook()
    {
        bool need = settings.IndicatorMode == 1 || capture != null || captureKey != null;
        if (need) InstallHook(); else RemoveHook();
    }

    void InstallHook()
    {
        if (hook != IntPtr.Zero) return;
        hookProc = HookCb;
        hook = Native.SetWindowsHookEx(13, hookProc, Native.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) Log.Info("Could not install the keyboard hook (double-tap flash and recording shortcuts will not work).");
    }

    void RemoveHook()
    {
        if (hook == IntPtr.Zero) return;
        Native.UnhookWindowsHookEx(hook);
        hook = IntPtr.Zero;
    }

    static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
    static bool IsModifierVk(int vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    static void CancelStartMenu()
    {
        Native.keybd_event(0xE8, 0, 0, UIntPtr.Zero);   // unassigned key: stops the Win key from opening Start on release
        Native.keybd_event(0xE8, 0, 2, UIntPtr.Zero);
    }

    IntPtr HookCb(int code, IntPtr w, IntPtr l)
    {
        try
        {
            if (code >= 0)
            {
                int msg = w.ToInt32();
                int vk = Marshal.ReadInt32(l);
                bool down = msg == 0x100 || msg == 0x104, up = msg == 0x101 || msg == 0x105;

                // recording the double-tap key in the settings window
                var ck = captureKey;
                if (ck != null && down)
                {
                    if (vk is 0x09 or 0x1B or 0x08 or 0x2E) return Native.CallNextHookEx(IntPtr.Zero, code, w, l);   // Tab/Esc/Backspace/Delete: let the box handle them
                    int pressed = vk;
                    BeginInvoke(() => ck(pressed));
                    if (IsModifierVk(vk)) return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
                    return (IntPtr)1;
                }

                DetectDoubleTap(vk, down, up);

                if (down)
                {
                    bool win = Down(0x5B) || Down(0x5C), ctrl = Down(0x11), alt = Down(0x12), shift = Down(0x10);

                    // recording a shortcut in the settings window
                    var cb = capture;
                    if (cb != null && !IsModifierVk(vk) && (win || ctrl || alt))
                    {
                        uint mods = (win ? Hk.WIN : 0u) | (ctrl ? Hk.CTRL : 0u) | (alt ? Hk.ALT : 0u) | (shift ? Hk.SHIFT : 0u);
                        uint k2 = (uint)vk;
                        BeginInvoke(() => cb(mods, k2));
                        CancelStartMenu();
                        return (IntPtr)1;
                    }
                }
            }
        }
        catch (Exception ex) { Log.Error("Keyboard hook", ex); }
        return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
    }

    // A "double tap" = the chosen key pressed and released twice quickly, with no other key in between.
    void DetectDoubleTap(int vk, bool down, bool up)
    {
        if (settings.IndicatorMode != 1 || capture != null) return;
        if (vk == settings.DoubleTapVk)
        {
            if (down)
            {
                if (!tapHeld) { tapHeld = true; tapDirty = false; tapDownAt = Environment.TickCount64; }
            }
            else if (up && tapHeld)
            {
                tapHeld = false;
                long now = Environment.TickCount64;
                if (!tapDirty && now - tapDownAt < 300)
                {
                    if (now - lastTapAt < 450) { lastTapAt = 0; BeginInvoke(() => ShowFlash()); }
                    else lastTapAt = now;
                }
                else lastTapAt = 0;
            }
        }
        else if (down)
        {
            tapDirty = true;                 // another key was used while the tap key was held
            if (!tapHeld) lastTapAt = 0;     // another key between the two taps cancels the double tap
        }
    }

    // ---------- window helpers ----------

    static void Reveal(IntPtr h)
    {
        if (Native.IsWindow(h)) Native.ShowWindow(h, Native.IsIconic(h) ? 7 : 8);   // 7 = keep minimized, 8 = show no-activate
    }

    bool Managed(IntPtr h) => !pinned.Contains(h) && Eligible(h);

    bool Eligible(IntPtr h)
    {
        if (!Native.IsWindowVisible(h)) return false;
        if (Native.GetWindowTextLength(h) == 0) return false;
        if (Native.GetWindow(h, 4) != IntPtr.Zero) return false;               // owned window
        if ((Native.GetWindowLong(h, -20) & 0x80) != 0) return false;          // tool window
        var sb = new StringBuilder(256); Native.GetClassName(h, sb, 256);
        string c = sb.ToString();
        if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return false;
        Native.DwmGetWindowAttribute(h, 14, out int cloaked, 4);
        if (cloaked != 0) return false;
        Native.GetWindowThreadProcessId(h, out uint pid);
        return pid != myPid;
    }

    static IntPtr WinMon(IntPtr h)
    {
        if (Native.IsIconic(h))
        {
            var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
            if (Native.GetWindowPlacement(h, ref wp)) return Native.MonitorFromRect(ref wp.rc, 2);
        }
        return Native.MonitorFromWindow(h, 2);
    }

    static IntPtr CursorMonitor()
    {
        Native.GetCursorPos(out var p);
        return Native.MonitorFromPoint(p, 2);
    }

    // ---------- core actions ----------

    int Cur(string mon) => cur.GetValueOrDefault(mon, 1);

    // The desktop next to c, or null at the end when going around is off.
    int? Neighbour(int c, int dir)
    {
        int max = settings.MaxDesktops, t = c + dir;
        if (t >= 1 && t <= max) return t;
        if (!settings.WrapAround) return null;
        return t < 1 ? max : 1;
    }

    void Switch(int dir)
    {
        CloseOverview();
        var mon = CursorMonitor();
        if (Neighbour(Cur(Monitors.KeyOf(mon)), dir) is int t) SwitchTo(mon, t);
    }

    // Shows desktop t on one monitor. focus = the window to bring forward (default: the topmost one).
    void SwitchTo(IntPtr mon, int t, IntPtr focus = default)
    {
        if (displayPending || t < 1 || t > settings.MaxDesktops) return;
        var info = Monitors.All().FirstOrDefault(m => m.Handle == mon);
        if (info == null) return;
        string key = info.Key;
        var bounds = info.Bounds;
        int c = Cur(key);
        if (t == c)
        {
            if (focus != IntPtr.Zero) Focus(focus); else Tip(DeskLabel(key, t));
            return;
        }

        // windows that popped back into view on their own now belong to the current desktop
        foreach (var l in store.Values) l.RemoveAll(h => !Native.IsWindow(h) || Native.IsWindowVisible(h));

        var list = new List<IntPtr>();                                          // z-order, topmost first
        Native.EnumWindows((h, _) =>
        {
            if (Managed(h) && WinMon(h) == mon) list.Add(h);
            return true;
        }, IntPtr.Zero);
        foreach (var h in list) Native.ShowWindow(h, 0);
        int stuck = list.Count(h => Native.IsWindowVisible(h));
        list = list.Where(h => !Native.IsWindowVisible(h)).ToList();            // skip windows we couldn't hide (e.g. elevated apps)
        store[(key, c)] = list;

        var incoming = store.GetValueOrDefault((key, t)) ?? new List<IntPtr>();
        store[(key, t)] = new List<IntPtr>();
        for (int i = incoming.Count - 1; i >= 0; i--) Reveal(incoming[i]);      // bottom first
        cur[key] = t;
        var front = focus != IntPtr.Zero ? focus : incoming.FirstOrDefault(h => Native.IsWindow(h) && !Native.IsIconic(h));
        if (front != IntPtr.Zero) Focus(front, restore: focus != IntPtr.Zero);

        Save();
        TakeSnapshot();
        RefreshBadges();
        if (stuck > 0)
        {
            Log.Info($"{stuck} window(s) could not be hidden (probably running as administrator).");
            Tip($"{DeskLabel(key, t)}\n{stuck} window(s) could not be moved (running as administrator?)", 2500, bounds);
        }
        else Tip(DeskLabel(key, t), at: bounds);
    }

    static void Focus(IntPtr h, bool restore = true)
    {
        if (!Native.IsWindow(h)) return;
        if (restore && Native.IsIconic(h)) Native.ShowWindow(h, 9);   // 9 = restore
        Native.SetForegroundWindow(h);
    }

    void MoveActive(int dir)
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero || !Managed(h)) return;
        if (Neighbour(Cur(Monitors.KeyOf(WinMon(h))), dir) is int t) SendWindow(h, t);
    }

    void SendActive(int t)
    {
        var h = Native.GetForegroundWindow();
        if (h != IntPtr.Zero && Managed(h)) SendWindow(h, t);
    }

    // Moves a visible window to desktop t of the monitor it is on.
    void SendWindow(IntPtr h, int t)
    {
        if (displayPending || t < 1 || t > settings.MaxDesktops) return;
        string key = Monitors.KeyOf(WinMon(h));
        if (t == Cur(key)) { Tip($"Already on {DeskLabel(key, t)}"); return; }
        Native.ShowWindow(h, 0);
        if (Native.IsWindowVisible(h))   // could not hide it
        {
            Log.Info("Could not hide the active window (probably running as administrator).");
            Tip("Can't move this window - it runs as administrator");
            return;
        }
        if (!store.TryGetValue((key, t), out var list)) store[(key, t)] = list = new List<IntPtr>();
        list.Remove(h);
        list.Insert(0, h);
        Save();
        TakeSnapshot();
        Tip($"Moved to {DeskLabel(key, t)}");
    }

    void TogglePin()
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero) return;
        if (pinned.Remove(h)) { Tip("Unpinned"); return; }
        if (!Managed(h)) return;
        pinned.Add(h);
        Tip("Pinned to all desktops");
    }

    void RestoreAll()
    {
        foreach (var list in store.Values)
            foreach (var h in list) Reveal(h);
    }

    // ---------- desktop names ----------

    static string NameKey(string mon, int desk) => mon + "|" + desk;

    public string? CustomName(string mon, int desk) =>
        settings.Names != null && settings.Names.TryGetValue(NameKey(mon, desk), out var n) && !string.IsNullOrWhiteSpace(n) ? n : null;

    public string DeskLabel(string mon, int desk) => CustomName(mon, desk) is string n ? $"{desk}: {n}" : $"Desktop {desk}";

    public void RenameDesktop(string mon, int desk, string name)
    {
        name = name.Trim();
        if (name.Length > Settings.MaxNameLength) name = name.Substring(0, Settings.MaxNameLength);
        settings.Names ??= new();
        if (name.Length == 0) settings.Names.Remove(NameKey(mon, desk)); else settings.Names[NameKey(mon, desk)] = name;
        settings.Save();
        RefreshBadges();
    }

    // ---------- overview ----------

    void CloseOverview()
    {
        var o = overview;
        overview = null;
        if (o != null && !o.IsDisposed) o.Close();
    }

    public void ToggleOverview()
    {
        if (overview != null && !overview.IsDisposed) { CloseOverview(); return; }
        if (displayPending) return;
        try
        {
            Theme.Refresh();
            var o = new Overview(this, CollectOverview());
            overview = o;
            o.FormClosed += (_, _) => { if (overview == o) overview = null; };
            o.Show();
        }
        catch (Exception ex) { overview = null; Log.Error("Opening the overview", ex); }
    }

    // Called by the overview: show a desktop, and optionally bring one of its windows forward.
    public void GoTo(string mon, int desk, IntPtr window)
    {
        var target = Monitors.All().FirstOrDefault(m => m.Key == mon);
        if (target != null) SwitchTo(target.Handle, desk, window);
    }

    List<MonView> CollectOverview()
    {
        foreach (var l in store.Values) l.RemoveAll(h => !Native.IsWindow(h) || Native.IsWindowVisible(h));
        var visible = new List<(IntPtr h, IntPtr mon)>();
        Native.EnumWindows((h, _) => { if (Eligible(h)) visible.Add((h, WinMon(h))); return true; }, IntPtr.Zero);

        var mouse = CursorMonitor();
        var result = new List<MonView>();
        foreach (var m in Monitors.All())
        {
            var view = new MonView { Title = $"Monitor {result.Count + 1}", HasMouse = m.Handle == mouse };
            for (int d = 1; d <= settings.MaxDesktops; d++)
            {
                bool now = d == Cur(m.Key);
                var handles = now ? visible.Where(v => v.mon == m.Handle).Select(v => v.h) : store.GetValueOrDefault((m.Key, d)) ?? new List<IntPtr>();
                view.Desks.Add(new DeskView
                {
                    Mon = m.Key, Index = d, Label = DeskLabel(m.Key, d), Current = now,
                    Windows = handles.Select(h => new WinView { Handle = h, Title = TitleOf(h), Icon = IconOf(h) }).ToList()
                });
            }
            result.Add(view);
        }
        return result;
    }

    static string TitleOf(IntPtr h)
    {
        var sb = new StringBuilder(256);
        Native.GetWindowText(h, sb, sb.Capacity);
        return sb.Length == 0 ? "(untitled)" : sb.ToString();
    }

    static Bitmap? IconOf(IntPtr h)
    {
        try
        {
            var icon = IntPtr.Zero;
            foreach (int kind in new[] { 1, 2, 0 })   // big, small2, small
            {
                // 2 = give up at once if the app is not responding
                if (Native.SendMessageTimeout(h, 0x7F, (IntPtr)kind, IntPtr.Zero, 2, 50, out icon) == IntPtr.Zero) { icon = IntPtr.Zero; break; }
                if (icon != IntPtr.Zero) break;
            }
            if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, -14);
            if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr(h, -34);
            if (icon == IntPtr.Zero) return null;
            using var ico = Icon.FromHandle(icon);   // the app owns the handle; this does not destroy it
            return ico.ToBitmap();
        }
        catch { return null; }   // a missing icon is not worth failing for
    }

    // ---------- monitor changes ----------

    static string ClassOf(IntPtr h)
    {
        var sb = new StringBuilder(256);
        Native.GetClassName(h, sb, 256);
        return sb.ToString();
    }

    static Placed Describe(IntPtr h, string mon, int desk)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>() };
        Native.GetWindowPlacement(h, ref wp);
        Native.GetWindowRect(h, out var rect);
        return new Placed
        {
            H = h, Pid = pid, Cls = ClassOf(h), Mon = mon, Desk = desk, Rect = rect, Normal = wp.rc,
            State = Native.IsIconic(h) ? 1 : Native.IsZoomed(h) ? 2 : 0
        };
    }

    // Remembers where every window is. By the time Windows reports a monitor change it has already moved
    // windows, so this has to be recorded beforehand (after each action, and every few seconds).
    void TakeSnapshot()
    {
        try
        {
            if (!settings.RememberLayouts || displayPending || Monitors.Signature() != setup) return;
            var layout = new SavedLayout { Cur = new Dictionary<string, int>(cur) };
            var keys = Monitors.All().ToDictionary(m => m.Handle, m => m.Key);
            Native.EnumWindows((h, _) =>
            {
                if (Eligible(h) && keys.TryGetValue(WinMon(h), out var mon)) layout.Windows.Add(Describe(h, mon, Cur(mon)));
                return true;
            }, IntPtr.Zero);
            foreach (var kv in store)
                foreach (var h in kv.Value)
                    if (Native.IsWindow(h) && !Native.IsWindowVisible(h)) layout.Windows.Add(Describe(h, kv.Key.Item1, kv.Key.Item2));
            if (!layouts.ContainsKey(setup) && layouts.Count >= 10) layouts.Remove(layouts.Keys.First());
            layouts[setup] = layout;
        }
        catch (Exception ex) { Log.Error("Remembering the window layout", ex); }
    }

    void ApplyMonitorChange()
    {
        string now = Monitors.Signature();
        if (!settings.RememberLayouts)
        {
            bool same = now == setup;
            setup = now;
            if (same) { RefreshBadges(); return; }   // only the resolution or arrangement changed
            ResetDesktops();
            Tip("Monitors changed - desktops reset");
            return;
        }

        var before = layouts.GetValueOrDefault(setup) ?? new SavedLayout();
        var known = layouts.GetValueOrDefault(now);        // what this set of monitors looked like last time
        var connected = Monitors.All().Select(m => m.Key).ToHashSet();
        var hidden = store.Values.SelectMany(l => l).ToHashSet();

        // Windows on monitors that are still here stay as they are; a remembered layout for this setup wins.
        var plan = new Dictionary<IntPtr, Placed>();
        foreach (var p in before.Windows.Where(p => connected.Contains(p.Mon))) plan[p.H] = p;
        if (known != null) foreach (var p in known.Windows.Where(p => connected.Contains(p.Mon))) plan[p.H] = p;

        var next = new Dictionary<string, int>();
        foreach (var mon in connected)
        {
            int d = known != null && known.Cur.TryGetValue(mon, out var k) ? k : Cur(mon);
            next[mon] = Math.Clamp(d, 1, settings.MaxDesktops);
        }
        cur.Clear();
        foreach (var kv in next) cur[kv.Key] = kv.Value;
        store.Clear();

        var handled = new HashSet<IntPtr>();
        foreach (var p in plan.Values)
        {
            if (!Native.IsWindow(p.H)) continue;
            Native.GetWindowThreadProcessId(p.H, out uint pid);
            if (pid != p.Pid || ClassOf(p.H) != p.Cls) continue;      // the handle now belongs to another window
            bool ours = hidden.Contains(p.H);
            if (!ours && !Eligible(p.H)) continue;                    // e.g. an app that closed itself to the tray
            handled.Add(p.H);

            if (Monitors.KeyOf(WinMon(p.H)) != p.Mon) PutBack(p);
            int desk = Math.Clamp(p.Desk, 1, settings.MaxDesktops);
            if (desk == Cur(p.Mon) || pinned.Contains(p.H))
            {
                if (ours) Reveal(p.H);
                continue;
            }
            if (Native.IsWindowVisible(p.H)) Native.ShowWindow(p.H, 0);
            if (Native.IsWindowVisible(p.H)) continue;                // could not hide it (administrator window)
            if (!store.TryGetValue((p.Mon, desk), out var list)) store[(p.Mon, desk)] = list = new List<IntPtr>();
            list.Add(p.H);
        }
        foreach (var h in hidden) if (!handled.Contains(h)) Reveal(h);   // its monitor is gone: show it where it is now

        bool changed = now != setup;
        setup = now;
        Save();
        TakeSnapshot();
        RefreshBadges();
        if (changed) Tip(known != null ? "Monitors changed - layout restored" : "Monitors changed");
    }

    static void PutBack(Placed p)
    {
        const uint flags = 0x4 | 0x10 | 0x4000;   // keep z-order, don't activate, don't wait for the app
        var wp = new Native.WINDOWPLACEMENT { length = Marshal.SizeOf<Native.WINDOWPLACEMENT>(), rc = p.Normal };
        switch (p.State)
        {
            case 1:
                wp.showCmd = 7;                    // minimized
                Native.SetWindowPlacement(p.H, ref wp);
                break;
            case 2:
                wp.showCmd = 4;                    // un-maximize on the right monitor first, then maximize there
                Native.SetWindowPlacement(p.H, ref wp);
                Native.ShowWindow(p.H, 3);
                break;
            default:
                if (Native.IsIconic(p.H) || Native.IsZoomed(p.H)) { wp.showCmd = 4; Native.SetWindowPlacement(p.H, ref wp); }
                Native.SetWindowPos(p.H, IntPtr.Zero, p.Rect.L, p.Rect.T, p.Rect.R - p.Rect.L, p.Rect.B - p.Rect.T, flags);
                break;
        }
    }

    // ---------- crash safety ----------

    void Save()
    {
        try
        {
            var items = new List<SavedWin>();
            foreach (var list in store.Values)
                foreach (var h in list)
                {
                    if (!Native.IsWindow(h)) continue;
                    Native.GetWindowThreadProcessId(h, out uint pid);
                    var sb = new StringBuilder(256); Native.GetClassName(h, sb, 256);
                    items.Add(new SavedWin { H = h.ToInt64(), Pid = pid, Cls = sb.ToString() });
                }
            if (items.Count == 0) { File.Delete(Paths.State); return; }
            Directory.CreateDirectory(Paths.Dir);
            File.WriteAllText(Paths.State, JsonSerializer.Serialize(items));
        }
        catch (Exception ex) { Log.Error("Saving window state", ex); }
    }

    void RecoverStaleWindows()   // windows left hidden by a crashed/killed previous run
    {
        try
        {
            if (!File.Exists(Paths.State)) return;
            var items = JsonSerializer.Deserialize<List<SavedWin>>(File.ReadAllText(Paths.State)) ?? new();
            foreach (var it in items)
            {
                var h = new IntPtr(it.H);
                if (!Native.IsWindow(h) || Native.IsWindowVisible(h)) continue;
                Native.GetWindowThreadProcessId(h, out uint pid);
                var sb = new StringBuilder(256); Native.GetClassName(h, sb, 256);
                if (pid == it.Pid && sb.ToString() == it.Cls && Native.GetWindowTextLength(h) > 0) Reveal(h);
            }
            File.Delete(Paths.State);
        }
        catch (Exception ex) { Log.Error("Recovering hidden windows", ex); }
    }

    // ---------- UI ----------

    void RefreshBadges()
    {
        foreach (var b in badges) { b.Close(); b.Dispose(); }
        badges.Clear();
        if (settings.IndicatorMode != 0) return;
        foreach (var m in Monitors.All())
        {
            int d = Cur(m.Key);
            var b = new Badge();
            b.Lbl.Text = CustomName(m.Key, d) is string n ? $"{d}: {n}" : d.ToString();
            b.Width = Math.Max(b.Width, TextRenderer.MeasureText(b.Lbl.Text, b.Lbl.Font).Width + 12);
            b.Location = new Point(m.Bounds.X + (m.Bounds.Width - b.Width) / 2, m.Bounds.Y + 2);
            b.Show();
            badges.Add(b);
        }
    }

    void ClearFlash()
    {
        foreach (var b in flashBadges) { b.Close(); b.Dispose(); }
        flashBadges.Clear();
    }

    void ShowFlash()
    {
        ClearFlash();
        foreach (var m in Monitors.All())
        {
            var b = new Badge(true);
            b.Lbl.Text = DeskLabel(m.Key, Cur(m.Key));
            b.Width = Math.Max(b.Width, TextRenderer.MeasureText(b.Lbl.Text, b.Lbl.Font).Width + 60);
            b.Location = new Point(m.Bounds.X + (m.Bounds.Width - b.Width) / 2, m.Bounds.Y + (m.Bounds.Height - b.Height) / 2);
            b.Show();
            flashBadges.Add(b);
        }
        flashTimer.Stop(); flashTimer.Start();
    }

    void Tip(string text, int ms = 900, Rectangle? at = null)
    {
        var s = at ?? Screen.FromPoint(Cursor.Position).Bounds;
        tip.Lbl.Text = text;
        var sz = TextRenderer.MeasureText(text, tip.Lbl.Font);
        tip.Size = new Size(Math.Max(220, sz.Width + 40), sz.Height + 30);
        tip.Location = new Point(s.X + (s.Width - tip.Width) / 2, s.Y + (s.Height - tip.Height) / 2);
        tip.Show();
        tipTimer.Stop(); tipTimer.Interval = ms; tipTimer.Start();
    }
}
