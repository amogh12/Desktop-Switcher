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

class Switcher : Form
{
    const int WM_HOTKEY = 0x0312;
    const uint MOD_NOREPEAT = 0x4000;

    readonly Settings settings = Settings.Load();
    readonly Dictionary<IntPtr, int> cur = new();                    // monitor -> desktop
    readonly Dictionary<(IntPtr, int), List<IntPtr>> store = new();  // (monitor, desk) -> hidden windows
    readonly HashSet<IntPtr> pinned = new();                         // windows shown on every desktop
    readonly List<Badge> badges = new();
    readonly NotifyIcon tray = new();
    readonly Form tip = new();
    readonly Label tipLabel = new();
    readonly System.Windows.Forms.Timer tipTimer = new() { Interval = 900 };
    readonly uint myPid = (uint)Environment.ProcessId;
    Native.HookProc? hookProc;
    IntPtr hook = IntPtr.Zero;
    long lastHookTick;
    Action<uint, uint>? capture;       // recording a shortcut (settings window)
    Action<int>? captureKey;           // recording the double-tap key (settings window)
    readonly List<Badge> flashBadges = new();
    readonly System.Windows.Forms.Timer flashTimer = new() { Interval = 1100 };
    bool tapHeld, tapDirty;
    long tapDownAt, lastTapAt;
    SettingsForm? settingsForm;

    public Dictionary<string, HotkeySpec>? Applied { get; private set; }

    public Switcher()
    {
        ShowInTaskbar = false; WindowState = FormWindowState.Minimized; Opacity = 0;

        var menu = new ContextMenuStrip();
        var open = menu.Items.Add("Settings...", null, (_, _) => ShowSettings());
        open.Font = new Font(open.Font, FontStyle.Bold);
        menu.Items.Add("Open log file", null, (_, _) => { if (!Log.Open()) Tip("No problems logged yet"); });
        menu.Items.Add("Restore all hidden windows", null, (_, _) => { RestoreAll(); store.Clear(); cur.Clear(); Save(); RefreshBadges(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Close());
        tray.Icon = AppIcon.Load(SystemInformation.SmallIconSize);
        tray.Text = "Desktop Switcher";
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
        tray.Visible = true;

        tip.FormBorderStyle = FormBorderStyle.None; tip.TopMost = true; tip.ShowInTaskbar = false;
        tip.StartPosition = FormStartPosition.Manual; tip.BackColor = Color.FromArgb(30, 30, 30);
        tip.Opacity = 0.9;
        tipLabel.Dock = DockStyle.Fill; tipLabel.ForeColor = Color.White;
        tipLabel.TextAlign = ContentAlignment.MiddleCenter;
        tipLabel.Font = new Font("Segoe UI", 14);
        tip.Controls.Add(tipLabel);
        tipTimer.Tick += (_, _) => { tipTimer.Stop(); tip.Hide(); };
        flashTimer.Tick += (_, _) => { flashTimer.Stop(); ClearFlash(); };

        CreateHandle();   // form is never shown, so create the window handle explicitly (needed for hotkeys)
    }

    // ---------- startup / shutdown ----------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RecoverStaleWindows();
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        UpdateHook();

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

        if (errs.Count > 0)
        {
            string text = "Some shortcuts could not be registered:\n" + string.Join("\n", errs.Select(x => x.msg)) + "\nPlease choose different ones.";
            BeginInvoke(() => ShowSettings(text));
        }
        else
        {
            BeginInvoke(() =>
            {
                var h = settings.Hotkeys!;
                string F(Act a) => h.TryGetValue(a.ToString(), out var v) ? Hk.Format(v) : "(none)";
                Tip($"Desktop Switcher is running\nSwitch: {F(Act.SwitchLeft)} / {F(Act.SwitchRight)}\nClick the tray icon for settings", 5000);
                RefreshBadges();
            });
        }
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(false);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        for (int i = 1; i <= 5; i++) Native.UnregisterHotKey(Handle, i);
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

    void OnDisplayChanged(object? s, EventArgs e) => BeginInvoke(() =>
    {
        RestoreAll(); store.Clear(); cur.Clear(); Save(); RefreshBadges();
        Tip("Monitors changed - desktops reset");
    });

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY)
        {
            try
            {
                switch ((Act)m.WParam.ToInt32())
                {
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
        for (int i = 1; i <= 5; i++) Native.UnregisterHotKey(Handle, i);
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

    public void SettingsChanged()
    {
        if (cur.Values.Any(v => v > settings.MaxDesktops)) { RestoreAll(); store.Clear(); cur.Clear(); Save(); }
        RefreshBadges();
        UpdateHook();
    }

    // ---------- keyboard hook: Win+Ctrl+Arrow override and shortcut capture ----------

    // The keyboard hook is only active while something needs it: the Win+Ctrl override, flash mode, or recording a key.
    void UpdateHook()
    {
        bool need = settings.OverrideNative || settings.IndicatorMode == 1 || capture != null || captureKey != null;
        if (need) InstallHook(); else RemoveHook();
    }

    void InstallHook()
    {
        if (hook != IntPtr.Zero) return;
        hookProc = HookCb;
        hook = Native.SetWindowsHookEx(13, hookProc, Native.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) Log.Info("Could not install the keyboard hook (Win+Ctrl override and double-tap flash will not work).");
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

                    // Win+Ctrl+Left/Right: switch only the monitor under the mouse
                    if (settings.OverrideNative && cb == null && (vk == 0x25 || vk == 0x27) && win && ctrl && !alt && !shift)
                    {
                        long now = Environment.TickCount64;
                        if (now - lastHookTick > 150)
                        {
                            lastHookTick = now;
                            int dir = vk == 0x25 ? -1 : 1;
                            BeginInvoke(() => Switch(dir));
                        }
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

    bool Managed(IntPtr h)
    {
        if (pinned.Contains(h)) return false;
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

    void Switch(int dir)
    {
        var mon = CursorMonitor();
        int c = cur.GetValueOrDefault(mon, 1), t = c + dir;
        if (t < 1 || t > settings.MaxDesktops) return;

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
        store[(mon, c)] = list;

        var incoming = store.GetValueOrDefault((mon, t)) ?? new List<IntPtr>();
        store[(mon, t)] = new List<IntPtr>();
        for (int i = incoming.Count - 1; i >= 0; i--) Reveal(incoming[i]);      // bottom first
        cur[mon] = t;
        var front = incoming.FirstOrDefault(h => Native.IsWindow(h) && !Native.IsIconic(h));
        if (front != IntPtr.Zero) Native.SetForegroundWindow(front);

        Save();
        RefreshBadges();
        if (stuck > 0)
        {
            Log.Info($"{stuck} window(s) could not be hidden (probably running as administrator).");
            Tip($"Desktop {t}\n{stuck} window(s) could not be moved (running as administrator?)", 2500);
        }
        else Tip($"Desktop {t}");
    }

    void MoveActive(int dir)
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero || !Managed(h)) return;
        var mon = WinMon(h);
        int t = cur.GetValueOrDefault(mon, 1) + dir;
        if (t < 1 || t > settings.MaxDesktops) return;
        Native.ShowWindow(h, 0);
        if (Native.IsWindowVisible(h))
        {
            Log.Info("Could not hide the active window (probably running as administrator).");
            Tip("Can't move this window - it runs as administrator");
            return;
        }                                  // could not hide it
        if (!store.TryGetValue((mon, t), out var list)) store[(mon, t)] = list = new List<IntPtr>();
        list.Insert(0, h);
        Save();
        Tip($"Moved to desktop {t}");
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
        foreach (var s in Screen.AllScreens)
        {
            var r = s.Bounds;
            var mon = Native.MonitorFromPoint(new Native.POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 }, 2);
            var b = new Badge();
            b.Lbl.Text = cur.GetValueOrDefault(mon, 1).ToString();
            b.Location = new Point(r.X + (r.Width - b.Width) / 2, r.Y + 2);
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
        foreach (var scr in Screen.AllScreens)
        {
            var r = scr.Bounds;
            var mon = Native.MonitorFromPoint(new Native.POINT { X = r.X + r.Width / 2, Y = r.Y + r.Height / 2 }, 2);
            var b = new Badge(true);
            b.Lbl.Text = $"Desktop {cur.GetValueOrDefault(mon, 1)}";
            b.Location = new Point(r.X + (r.Width - b.Width) / 2, r.Y + (r.Height - b.Height) / 2);
            b.Show();
            flashBadges.Add(b);
        }
        flashTimer.Stop(); flashTimer.Start();
    }

    void Tip(string text, int ms = 900)
    {
        var s = Screen.FromPoint(Cursor.Position).Bounds;
        tipLabel.Text = text;
        var sz = TextRenderer.MeasureText(text, tipLabel.Font);
        tip.Size = new Size(Math.Max(220, sz.Width + 40), sz.Height + 30);
        tip.Location = new Point(s.X + (s.Width - tip.Width) / 2, s.Y + (s.Height - tip.Height) / 2);
        tip.Show();
        tipTimer.Stop(); tipTimer.Interval = ms; tipTimer.Start();
    }
}
