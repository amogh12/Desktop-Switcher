namespace DesktopSwitcher;

class HotkeyBox : TextBox
{
    public HotkeySpec? Value { get; private set; }
    public Switcher? App;
    public event EventHandler? ValueChanged;

    public HotkeyBox()
    {
        ReadOnly = true; ShortcutsEnabled = false; Cursor = Cursors.Hand; BackColor = SystemColors.Window;
        Text = "(none)";
    }

    public void SetValue(HotkeySpec? v)
    {
        Value = v;
        Text = v == null ? "(none)" : Hk.Format(v);
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Text = "Press the shortcut...";
        App?.BeginCapture((mods, vk) =>
        {
            Value = new HotkeySpec { Mods = mods, Vk = vk };
            Text = Hk.Format(Value);
            ValueChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        App?.EndCapture();
        Text = Value == null ? "(none)" : Hk.Format(Value);
    }

    // Esc leaves the box instead of closing the window.
    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; FindForm()?.SelectNextControl(this, true, true, true, true); return; }
        if (e.KeyCode == Keys.Tab) { base.OnKeyDown(e); return; }
        if ((e.KeyCode == Keys.Back || e.KeyCode == Keys.Delete) && e.Modifiers == Keys.None)
        {
            Value = null;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        e.SuppressKeyPress = true;
        e.Handled = true;
    }
}

class FlashKeyBox : TextBox
{
    public int Vk { get; private set; } = 0xA3;
    public Switcher? App;
    public event EventHandler? ValueChanged;
    public event Action<string>? Rejected;

    public FlashKeyBox()
    {
        ReadOnly = true; ShortcutsEnabled = false; Cursor = Cursors.Hand; BackColor = SystemColors.Window;
        Text = Hk.KeyName(Vk);
    }

    public void SetVk(int vk)
    {
        Vk = vk;
        Text = Hk.KeyName(vk);
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Text = "Press the key...";
        App?.BeginCaptureKey(vk =>
        {
            var problem = Hk.FlashKeyProblem(vk);
            if (problem != null) { Rejected?.Invoke(problem); return; }
            if (vk != Vk) SetVk(vk);
            else Text = Hk.KeyName(Vk);
        });
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        App?.EndCapture();
        Text = Hk.KeyName(Vk);
    }

    // Esc leaves the box instead of closing the window.
    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Escape || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; FindForm()?.SelectNextControl(this, true, true, true, true); return; }
        if (e.KeyCode == Keys.Tab) { base.OnKeyDown(e); return; }
        e.SuppressKeyPress = true;
        e.Handled = true;
    }
}

// An on/off switch. Still a CheckBox underneath, so keyboard and screen readers work as usual.
class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        AutoSize = false; Size = new Size(44, 24); Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int h = Height - 5, w = Width - 5;
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddArc(2, 2, h, h, 90, 180);
        path.AddArc(2 + w - h, 2, h, h, 270, 180);
        path.CloseFigure();
        using (var fill = new SolidBrush(Checked ? Theme.Accent : Theme.SwitchOff)) g.FillPath(fill, path);
        int k = h - 6;
        g.FillEllipse(Brushes.White, Checked ? 2 + w - k - 3 : 5, 5, k, k);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }
}

class CardPanel : TableLayoutPanel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Line);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}

class MutedLabel : Label { }   // explanation text, drawn in a softer color

// A row of buttons where exactly one is chosen.
class ChoiceRow : FlowLayoutPanel
{
    readonly List<RadioButton> buttons = new();
    public event EventHandler? SelectedIndexChanged;

    public ChoiceRow(params string[] texts)
    {
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = false; Margin = new Padding(0);
        foreach (var text in texts)
        {
            var b = new RadioButton
            {
                Text = text, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = true, MinimumSize = new Size(42, 32),
                Padding = new Padding(4, 0, 4, 0), TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0, 0, 6, 0)
            };
            b.CheckedChanged += (_, _) => { if (b.Checked) SelectedIndexChanged?.Invoke(this, EventArgs.Empty); };
            buttons.Add(b);
            Controls.Add(b);
        }
    }

    public int SelectedIndex
    {
        get => buttons.FindIndex(b => b.Checked);
        set => buttons[Math.Clamp(value, 0, buttons.Count - 1)].Checked = true;
    }
}

class SettingsForm : Form
{
    static readonly uint[] NumberChoices = { Hk.CTRL | Hk.ALT, Hk.WIN | Hk.CTRL | Hk.ALT, 0 };

    readonly Switcher app;
    readonly Settings s;
    readonly Dictionary<Act, HotkeyBox> boxes = new();
    readonly ToggleSwitch chkAuto = new(), chkWrap = new(), chkLayouts = new();
    readonly ChoiceRow indicator = new("Always show it", "Flash on double-tap", "Off");
    readonly ChoiceRow numbers = new("Ctrl+Alt+number", "Win+Ctrl+Alt+number", "Off");
    readonly ChoiceRow count = new(Enumerable.Range(Settings.MinCount, Settings.MaxCount - Settings.MinCount + 1).Select(n => n.ToString()).ToArray());
    readonly ChoiceRow updates = new("Tell me", "Automatic", "Off");
    readonly Label updateStatus = new MutedLabel { AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(0, 0, 0, 6) };
    readonly Button btnCheck = MakeButton("Check now"), btnUpdate = MakeButton("Update now");
    string? statusKind;    // null = hint, "ok" or "error"
    readonly FlashKeyBox flashBox = new() { Width = 130 };
    readonly Button btnFlashReset = MakeButton("Reset");
    readonly Panel host = new() { Dock = DockStyle.Fill };
    readonly FlowLayoutPanel nav = new()
    {
        Dock = DockStyle.Left, Width = 170, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        Padding = new Padding(10, 14, 10, 10)
    };
    readonly TableLayoutPanel footer;
    readonly Label status = new() { AutoSize = true, MinimumSize = new Size(600, 34), MaximumSize = new Size(600, 0), TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(3) };
    bool loading = true;   // true while the form is being filled in: changes are not saved

    static Button MakeButton(string text) => new()
    {
        Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(70, 28), Padding = new Padding(6, 1, 6, 1), Margin = new Padding(3), FlatStyle = FlatStyle.Flat
    };

    static FlowLayoutPanel Flow(FlowDirection dir) => new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = dir,
        WrapContents = false, Margin = new Padding(0)
    };

    // Adds a page and its button in the left column. Returns the column that holds the page's cards.
    TableLayoutPanel AddPage(string title)
    {
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 20, 10), Visible = false };
        page.HandleCreated += (_, _) => Theme.ApplyScrollBars(page.Handle);
        var column = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        column.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 15F, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, 10) });
        page.Controls.Add(column);
        host.Controls.Add(page);

        var button = new RadioButton
        {
            Text = title, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = false, Size = new Size(150, 36),
            TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 0, 0), Margin = new Padding(0, 0, 0, 4)
        };
        button.CheckedChanged += (_, _) => page.Visible = button.Checked;
        nav.Controls.Add(button);
        return column;
    }

    // One box: title and explanation on the left, the control on the right, optionally something wide underneath.
    static void AddCard(TableLayoutPanel page, string title, string about, Control? right = null, Control? below = null)
    {
        var card = new CardPanel
        {
            ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill,
            Padding = new Padding(14, 10, 14, 10), Margin = new Padding(0, 0, 0, 8)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var words = Flow(FlowDirection.TopDown);
        words.Anchor = AnchorStyles.Left;
        int width = right == null ? 520 : 320;
        words.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI", 9.5F, FontStyle.Bold), AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0) });
        if (about.Length > 0)
            words.Controls.Add(new MutedLabel { Text = about, AutoSize = true, MaximumSize = new Size(width, 0), Margin = new Padding(0, 2, 0, 0) });
        card.Controls.Add(words, 0, 0);
        if (right != null)
        {
            right.Anchor = AnchorStyles.Right;
            right.AccessibleName ??= title;
            card.Controls.Add(right, 1, 0);
        }
        else card.SetColumnSpan(words, 2);
        if (below != null)
        {
            below.Margin = new Padding(0, 8, 0, 0);
            card.Controls.Add(below, 0, 1);
            card.SetColumnSpan(below, 2);
        }
        page.Controls.Add(card);
    }

    public SettingsForm(Switcher app, Settings s)
    {
        this.app = app; this.s = s;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Desktop Switcher - Settings";
        Icon = AppIcon.Load(SystemInformation.SmallIconSize);
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        ClientSize = new Size(800, 640);

        BuildDesktopsPage();
        BuildShortcutsPage();
        BuildGeneralPage();
        BuildAboutPage();

        footer = new TableLayoutPanel
        {
            ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Bottom,
            Padding = new Padding(12, 6, 12, 6)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var btnClose = MakeButton("Close");
        btnClose.Anchor = AnchorStyles.Right;
        btnClose.Click += (_, _) => Close();
        CancelButton = btnClose;
        footer.Controls.Add(status, 0, 0);
        footer.Controls.Add(btnClose, 1, 0);

        Controls.Add(host);     // docking runs from the last control added to the first
        Controls.Add(nav);
        Controls.Add(footer);
        ((RadioButton)nav.Controls[0]).Checked = true;

        chkAuto.Checked = Settings.IsAutostart();
        chkWrap.Checked = s.WrapAround;
        chkLayouts.Checked = s.RememberLayouts;
        indicator.SelectedIndex = Math.Clamp(s.IndicatorMode, 0, 2);
        numbers.SelectedIndex = Math.Max(0, Array.IndexOf(NumberChoices, s.NumberMods ?? 0));
        flashBox.SetVk(s.DoubleTapVk);
        flashBox.Enabled = btnFlashReset.Enabled = indicator.SelectedIndex == 1;
        count.SelectedIndex = s.MaxDesktops - Settings.MinCount;
        updates.SelectedIndex = s.UpdateMode;
        var map = s.Hotkeys ?? Hk.Defaults(Hk.WIN | Hk.ALT);
        foreach (var kv in boxes)
            kv.Value.SetValue(map.TryGetValue(kv.Key.ToString(), out var hk) ? hk.Clone() : null);
        ApplyTheme();
        if (Revalidate()) ShowHint();

        foreach (var c in new[] { chkAuto, chkWrap, chkLayouts }) c.CheckedChanged += (_, _) => AutoSave();
        foreach (var r in AllControls(this).OfType<RadioButton>()) r.CheckedChanged += (_, _) => StyleRadio(r);
        count.SelectedIndexChanged += (_, _) => AutoSave();
        updates.SelectedIndexChanged += (_, _) => AutoSave();
        app.Updates.Changed += ShowUpdateState;
        ShowUpdateState();
        numbers.SelectedIndexChanged += (_, _) => AutoSave();
        indicator.SelectedIndexChanged += (_, _) =>
        {
            flashBox.Enabled = btnFlashReset.Enabled = indicator.SelectedIndex == 1;
            AutoSave();
        };
        flashBox.ValueChanged += (_, _) => AutoSave();
        flashBox.Rejected += msg => ShowMessage(msg, true);
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        ResumeLayout(true);
        loading = false;
    }

    // ---------- light / dark ----------

    void OnUserPreferenceChanged(object? sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (IsDisposed || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            if (!Theme.Refresh()) return;
            ApplyTheme();
            Revalidate();   // puts the red marks back on conflicting shortcuts
        });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyTitleBar(Handle);
    }

    static IEnumerable<Control> AllControls(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(c => AllControls(c).Prepend(c));

    // Anything not listed here takes its colors from the control it sits in.
    void ApplyTheme()
    {
        BackColor = Theme.Page; ForeColor = Theme.Text;
        nav.BackColor = Theme.Nav; footer.BackColor = Theme.Card;
        foreach (var c in AllControls(this))
            switch (c)
            {
                case CardPanel: c.BackColor = Theme.Card; break;
                case MutedLabel: c.ForeColor = Theme.Muted; break;
                case TextBox t: t.BorderStyle = BorderStyle.FixedSingle; t.BackColor = Theme.Input; t.ForeColor = Theme.Text; break;
                case RadioButton r: StyleRadio(r); break;
                case Button b:
                    b.BackColor = Theme.Button; b.ForeColor = Theme.Text;
                    b.FlatAppearance.BorderColor = Theme.Line;
                    b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = Theme.Hover;
                    break;
            }
        ColorStatus();
        if (IsHandleCreated) Theme.ApplyTitleBar(Handle);
        foreach (Control page in host.Controls) if (page.IsHandleCreated) Theme.ApplyScrollBars(page.Handle);
        Invalidate(true);
    }

    void StyleRadio(RadioButton r)
    {
        bool inNav = r.Parent == nav;
        var on = inNav ? Theme.Card : Theme.Accent;
        r.BackColor = r.Checked ? on : inNav ? Theme.Nav : Theme.Button;
        r.ForeColor = r.Checked && !inNav ? Color.White : Theme.Text;
        r.FlatAppearance.BorderSize = inNav ? 0 : 1;
        r.FlatAppearance.BorderColor = Theme.Line;
        r.FlatAppearance.CheckedBackColor = on;
        r.FlatAppearance.MouseOverBackColor = r.FlatAppearance.MouseDownBackColor = r.Checked ? on : Theme.Hover;
    }

    void ColorStatus() => status.ForeColor = statusKind switch { "error" => Theme.Error, "ok" => Theme.Good, _ => Theme.Muted };

    void BuildDesktopsPage()
    {
        var page = AddPage("Desktops");

        AddCard(page, "Desktops on each monitor", "Windows on a desktop you remove move to the last one that is left.", null, count);
        AddCard(page, "Go around at the ends", "Going right from the last desktop takes you to the first, and the other way round.", chkWrap);
        AddCard(page, "Remember desktops when monitors change", "Unplug or dock, and windows return to their monitor and desktop when that screen is back.", chkLayouts);

        var open = MakeButton("Open overview");
        open.Click += (_, _) => app.ToggleOverview();
        AddCard(page, "Overview", "See every desktop and its windows, search them, and rename desktops.", open);
    }

    void BuildShortcutsPage()
    {
        var page = AddPage("Shortcuts");

        var rows = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        for (int i = 0; i < 3; i++) rows.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        int row = 0;
        foreach (Act a in new[] { Act.SwitchLeft, Act.SwitchRight, Act.Overview, Act.MoveLeft, Act.MoveRight, Act.Pin })
        {
            var act = a;
            var box = new HotkeyBox { Width = 190, Margin = new Padding(3), App = app, AccessibleName = Hk.Name(a) };
            box.ValueChanged += (_, _) => { if (!loading) AutoSave(); };
            boxes[a] = box;
            var reset = MakeButton("Reset");
            reset.AccessibleName = "Reset: " + Hk.Name(a);
            reset.Click += (_, _) => box.SetValue(Hk.Default(act, Hk.WIN | Hk.ALT));
            rows.Controls.Add(new Label { Text = Hk.Name(a), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 14, 3) }, 0, row);
            rows.Controls.Add(box, 1, row);
            rows.Controls.Add(reset, 2, row);
            row++;
        }
        var defaults = MakeButton("Restore default shortcuts");
        defaults.Margin = new Padding(0, 8, 0, 0);
        defaults.Click += (_, _) =>
        {
            loading = true;
            foreach (var kv in boxes) kv.Value.SetValue(Hk.Default(kv.Key, Hk.WIN | Hk.ALT));
            loading = false;
            AutoSave();
        };
        rows.Controls.Add(defaults, 0, row);
        rows.SetColumnSpan(defaults, 3);
        AddCard(page, "Shortcuts", "Click a box and press the keys you want. Backspace clears it, Esc cancels.", null, rows);

        AddCard(page, "Go straight to a desktop", "Press these keys with 1 to 9. Add Shift to send the active window there instead.", null, numbers);
    }

    void BuildGeneralPage()
    {
        var page = AddPage("General");
        AddCard(page, "Start with Windows", "Desktop Switcher starts when you sign in.", chkAuto);
        AddCard(page, "Updates", "Looks at GitHub once a day. Automatic downloads the new version and installs it the next time the app starts.", null, updates);

        AddCard(page, "Desktop number on screen", "Shows which desktop each monitor is on.", null, indicator);

        flashBox.App = app; flashBox.Margin = new Padding(3, 4, 3, 3);
        btnFlashReset.Click += (_, _) => { if (flashBox.Vk != 0xA3) flashBox.SetVk(0xA3); };
        var flash = Flow(FlowDirection.LeftToRight);
        flash.Controls.Add(flashBox);
        flash.Controls.Add(btnFlashReset);
        AddCard(page, "Double-tap key", "Used when the number is set to flash. Click the box and press a key.", flash);
    }

    void BuildAboutPage()
    {
        var page = AddPage("About");
        var site = MakeButton("Open GitHub page");
        site.Click += (_, _) => Updater.OpenPage(Updater.RepoUrl);
        AddCard(page, "Desktop Switcher", $"Version {Updater.Current}", site);

        btnCheck.Margin = new Padding(0, 0, 6, 0);
        btnCheck.Click += async (_, _) => await app.Updates.CheckAsync(true);
        btnUpdate.Click += async (_, _) => await app.Updates.UpdateNowAsync();
        var buttons = Flow(FlowDirection.LeftToRight);
        buttons.Controls.Add(btnCheck);
        buttons.Controls.Add(btnUpdate);
        var state = Flow(FlowDirection.TopDown);
        state.Controls.Add(updateStatus);
        state.Controls.Add(buttons);
        AddCard(page, "Updates", "Updating restarts the app and brings all windows back to desktop 1.", null, state);

        var restore = MakeButton("Show all windows");
        restore.Click += (_, _) => { app.ResetDesktops(); ShowMessage("All windows are visible again.", false); };
        AddCard(page, "Missing a window?", "Brings back every hidden window and puts all monitors on desktop 1.", restore);

        var log = MakeButton("Open log");
        log.Click += (_, _) => { if (!Log.Open()) ShowMessage("No problems logged yet.", false); };
        AddCard(page, "Something not working?", "The log lists problems. It holds no keystrokes and no window titles.", log);
    }

    void ShowUpdateState()
    {
        var u = app.Updates;
        updateStatus.Text = u.Status.Length > 0 ? u.Status
            : s.LastUpdateCheck is DateTime last ? $"Last checked {last.ToLocalTime():g}." : "Not checked yet.";
        btnCheck.Enabled = !u.Busy && !u.Ready;
        btnUpdate.Visible = u.Available != null;
        btnUpdate.Enabled = !u.Busy;
        btnUpdate.Text = u.Ready ? "Restart and update" : "Update now";
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        if (Height > area.Height) { Height = area.Height; Top = area.Top; }   // pages scroll on small screens
        MinimumSize = new Size(Width, Math.Min(Height, 420));
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        app.Updates.Changed -= ShowUpdateState;
        app.EndCapture();
        base.OnFormClosed(e);
    }

    void ShowHint()
    {
        statusKind = null; ColorStatus();
        status.Text = "Changes are saved automatically.";
    }

    public void ShowMessage(string text, bool error)
    {
        statusKind = error ? "error" : "ok"; ColorStatus();
        status.Text = text;
    }

    int DesktopCount => count.SelectedIndex + Settings.MinCount;
    uint NumberMods => NumberChoices[Math.Max(0, numbers.SelectedIndex)];

    // Checks the form for conflicts (reserved combos, duplicates). Returns true when clean.
    bool Revalidate()
    {
        foreach (var b in boxes.Values) b.BackColor = Theme.Input;
        var msgs = new List<string>();

        foreach (var kv in boxes)
        {
            var v = kv.Value.Value;
            if (v == null) continue;
            var reason = Hk.Reserved(v) ?? (Hk.IsNumberKey(v, NumberMods) ? "is used to go straight to a desktop" : null);
            if (reason != null)
            {
                msgs.Add($"\"{Hk.Name(kv.Key)}\": {Hk.Format(v)} {reason}.");
                kv.Value.BackColor = Theme.Bad;
            }
        }
        foreach (var g in boxes.Where(k => k.Value.Value != null).GroupBy(k => Hk.Format(k.Value.Value!)))
        {
            if (g.Count() < 2) continue;
            msgs.Add($"{g.Key} is assigned to more than one action: {string.Join(", ", g.Select(x => Hk.Name(x.Key)))}.");
            foreach (var x in g) x.Value.BackColor = Theme.Bad;
        }

        if (msgs.Count > 0)
        {
            ShowMessage(string.Join("\n", msgs) + "\nShortcuts are not saved until this is fixed.", true);
            return false;
        }
        return true;
    }

    // Called after every change: saves immediately. Shortcuts are only applied when they are conflict-free.
    void AutoSave()
    {
        if (loading) return;

        s.WrapAround = chkWrap.Checked;
        s.RememberLayouts = chkLayouts.Checked;
        s.IndicatorMode = indicator.SelectedIndex;
        s.DoubleTapVk = flashBox.Vk;
        s.MaxDesktops = DesktopCount;
        s.UpdateMode = updates.SelectedIndex;
        Settings.SetAutostart(chkAuto.Checked);
        s.Save();
        app.SettingsChanged();

        if (!Revalidate()) return;   // duplicate/reserved shortcut: message already shown, shortcuts wait for a fix

        var map = new Dictionary<string, HotkeySpec>();
        foreach (var kv in boxes)
            if (kv.Value.Value != null) map[kv.Key.ToString()] = kv.Value.Value.Clone();

        var old = app.Applied ?? Hk.Defaults(Hk.WIN | Hk.ALT);
        app.ClearNumberKeys();       // so a freed number combo can be used for a shortcut, and the other way round
        var errs = app.ApplyHotkeys(map);
        if (errs.Count > 0)
        {
            app.ApplyHotkeys(old);   // roll back to what was working
            app.ApplyNumberKeys();
            loading = true;
            foreach (var (act, _) in errs)
                boxes[act].SetValue(old.TryGetValue(act.ToString(), out var prev) ? prev.Clone() : null);
            loading = false;
            Revalidate();
            ShowMessage(string.Join("\n", errs.Select(x => x.msg)) + "\nKept your previous shortcut.", true);
            return;
        }

        s.Hotkeys = map;
        s.NumberMods = NumberMods;
        s.Save();
        var numberProblem = app.ApplyNumberKeys();
        if (numberProblem != null) ShowMessage(numberProblem, true);
        else ShowMessage("Saved.", false);
    }
}
