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

    protected override void OnKeyDown(KeyEventArgs e)
    {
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

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Tab) { base.OnKeyDown(e); return; }
        e.SuppressKeyPress = true;
        e.Handled = true;
    }
}

class SettingsForm : Form
{
    static readonly Color Bad = Color.MistyRose;
    readonly Switcher app;
    readonly Settings s;
    readonly Dictionary<Act, HotkeyBox> boxes = new();
    readonly CheckBox chkAuto = new() { Text = "Start Desktop Switcher when Windows starts", AutoSize = true };
    readonly CheckBox chkOverride = new() { Text = "Make Win+Ctrl+Left/Right switch only the monitor under the mouse", AutoSize = true };
    readonly ComboBox cmbIndicator = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 340 };
    readonly FlashKeyBox flashBox = new() { Width = 150 };
    readonly Button btnFlashReset = MakeButton("Reset");
    readonly FlowLayoutPanel flashRow = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 2, 0, 0)
    };
    readonly NumericUpDown numDesk = new() { Minimum = 2, Maximum = 9, Width = 60 };
    readonly Label status = new() { AutoSize = true, MinimumSize = new Size(560, 54), MaximumSize = new Size(560, 0), Margin = new Padding(3, 10, 3, 10) };
    bool loading = true;   // true while the form is being filled in: changes are not saved

    static Button MakeButton(string text) => new()
    {
        Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        MinimumSize = new Size(90, 30), Padding = new Padding(8, 2, 8, 2), Margin = new Padding(4)
    };

    static GroupBox MakeGroup(string text) => new()
    {
        Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(10, 6, 10, 10), Dock = DockStyle.Fill, Margin = new Padding(3, 8, 3, 4)
    };

    public SettingsForm(Switcher app, Settings s)
    {
        this.app = app; this.s = s;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Desktop Switcher - Settings";
        Icon = AppIcon.Load(SystemInformation.SmallIconSize);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var root = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill, Padding = new Padding(16)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        root.Controls.Add(new Label
        {
            Text = "Desktop Switcher", Font = new Font("Segoe UI", 14F, FontStyle.Bold),
            AutoSize = true, Margin = new Padding(3, 0, 3, 4)
        });

        var ver = typeof(SettingsForm).Assembly.GetName().Version;
        root.Controls.Add(new Label
        {
            Text = ver == null ? "" : $"Version {ver.Major}.{ver.Minor}.{ver.Build}",
            ForeColor = SystemColors.GrayText, AutoSize = true, Margin = new Padding(3, 0, 3, 4)
        });

        // ----- General -----
        var general = MakeGroup("General");
        var gl = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        foreach (var c in new CheckBox[] { chkAuto, chkOverride })
        {
            c.Margin = new Padding(3, 4, 3, 4);
            gl.Controls.Add(c);
        }
        var indRow = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 4, 0, 0)
        };
        indRow.Controls.Add(new Label { Text = "Desktop indicator:", AutoSize = true, Margin = new Padding(3, 6, 8, 3) });
        cmbIndicator.Items.AddRange(new object[]
        {
            "Always show the number at the top of each monitor",
            "Flash the number when I double-tap the key below",
            "Off"
        });
        cmbIndicator.Margin = new Padding(3);
        indRow.Controls.Add(cmbIndicator);
        gl.Controls.Add(indRow);

        flashRow.Controls.Add(new Label { Text = "Double-tap key:", AutoSize = true, Margin = new Padding(3, 6, 8, 3) });
        flashBox.App = app; flashBox.Margin = new Padding(3);
        btnFlashReset.MinimumSize = new Size(70, 28);
        btnFlashReset.Click += (_, _) => { if (flashBox.Vk != 0xA3) flashBox.SetVk(0xA3); };
        flashRow.Controls.Add(flashBox);
        flashRow.Controls.Add(btnFlashReset);
        gl.Controls.Add(flashRow);

        var deskRow = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 4, 0, 0)
        };
        deskRow.Controls.Add(new Label { Text = "Desktops per monitor:", AutoSize = true, Margin = new Padding(3, 6, 8, 3) });
        numDesk.Margin = new Padding(3);
        deskRow.Controls.Add(numDesk);
        gl.Controls.Add(deskRow);
        general.Controls.Add(gl);
        root.Controls.Add(general);

        // ----- Shortcuts -----
        var keys = MakeGroup("Shortcuts");
        var kl = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        for (int i = 0; i < 3; i++) kl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var hint = new Label
        {
            Text = "Click a box, then press the shortcut you want. Backspace clears it.",
            AutoSize = true, Margin = new Padding(3, 0, 3, 8)
        };
        kl.Controls.Add(hint, 0, 0);
        kl.SetColumnSpan(hint, 3);
        int row = 1;
        foreach (Act a in Enum.GetValues<Act>())
        {
            var act = a;
            var box = new HotkeyBox { Width = 240, Margin = new Padding(3, 3, 3, 3), App = app };
            box.ValueChanged += (_, _) => { if (!loading) AutoSave(); };
            boxes[a] = box;
            var reset = MakeButton("Reset");
            reset.MinimumSize = new Size(70, 28);
            reset.Click += (_, _) => box.SetValue(Hk.Default(act, Hk.WIN | Hk.ALT));
            kl.Controls.Add(new Label { Text = Hk.Name(a), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 3, 16, 3) }, 0, row);
            kl.Controls.Add(box, 1, row);
            kl.Controls.Add(reset, 2, row);
            row++;
        }
        var btnDefaults = MakeButton("Restore default shortcuts");
        btnDefaults.Margin = new Padding(3, 10, 3, 3);
        btnDefaults.Anchor = AnchorStyles.Left;
        btnDefaults.Click += (_, _) =>
        {
            loading = true;
            foreach (var kv in boxes) kv.Value.SetValue(Hk.Default(kv.Key, Hk.WIN | Hk.ALT));
            loading = false;
            AutoSave();
        };
        kl.Controls.Add(btnDefaults, 0, row);
        kl.SetColumnSpan(btnDefaults, 3);
        keys.Controls.Add(kl);
        root.Controls.Add(keys);

        // ----- status + buttons -----
        root.Controls.Add(status);

        var bottom = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var btnClose = MakeButton("Close");
        btnClose.Click += (_, _) => Close();
        CancelButton = btnClose;
        var right = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0)
        };
        right.Controls.Add(btnClose);
        bottom.Controls.Add(right, 1, 0);
        root.Controls.Add(bottom);

        Controls.Add(root);

        chkAuto.Checked = Settings.IsAutostart();
        chkOverride.Checked = s.OverrideNative;
        cmbIndicator.SelectedIndex = Math.Clamp(s.IndicatorMode, 0, 2);
        flashBox.SetVk(s.DoubleTapVk);
        flashRow.Enabled = cmbIndicator.SelectedIndex == 1;
        numDesk.Value = Math.Clamp(s.MaxDesktops, 2, 9);
        var map = s.Hotkeys ?? Hk.Defaults(Hk.WIN | Hk.ALT);
        foreach (var kv in boxes)
            kv.Value.SetValue(map.TryGetValue(kv.Key.ToString(), out var hk) ? hk.Clone() : null);
        Revalidate();

        chkAuto.CheckedChanged += (_, _) => AutoSave();
        chkOverride.CheckedChanged += (_, _) => AutoSave();
        cmbIndicator.SelectedIndexChanged += (_, _) => { flashRow.Enabled = cmbIndicator.SelectedIndex == 1; AutoSave(); };
        flashBox.ValueChanged += (_, _) => AutoSave();
        flashBox.Rejected += msg => ShowMessage(msg, true);
        numDesk.ValueChanged += (_, _) => AutoSave();
        loading = false;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        app.EndCapture();
        base.OnFormClosed(e);
    }

    public void ShowMessage(string text, bool error)
    {
        status.ForeColor = error ? Color.Firebrick : Color.SeaGreen;
        status.Text = text;
    }

    // Checks the form for conflicts (reserved combos, duplicates). Returns true when clean.
    bool Revalidate()
    {
        foreach (var b in boxes.Values) b.BackColor = SystemColors.Window;
        var msgs = new List<string>();

        foreach (var kv in boxes)
        {
            var v = kv.Value.Value;
            if (v == null) continue;
            var reason = Hk.Reserved(v);
            if (reason != null)
            {
                msgs.Add($"\"{Hk.Name(kv.Key)}\": {Hk.Format(v)} {reason}.");
                kv.Value.BackColor = Bad;
            }
        }
        foreach (var g in boxes.Where(k => k.Value.Value != null).GroupBy(k => Hk.Format(k.Value.Value!)))
        {
            if (g.Count() < 2) continue;
            msgs.Add($"{g.Key} is assigned to more than one action: {string.Join(", ", g.Select(x => Hk.Name(x.Key)))}.");
            foreach (var x in g) x.Value.BackColor = Bad;
        }

        if (msgs.Count > 0)
        {
            ShowMessage(string.Join("\n", msgs) + "\nShortcuts are not saved until this is fixed.", true);
            return false;
        }
        status.Text = "";
        return true;
    }

    // Called after every change: saves immediately. Shortcuts are only applied when they are conflict-free.
    void AutoSave()
    {
        if (loading) return;

        s.OverrideNative = chkOverride.Checked;
        s.IndicatorMode = cmbIndicator.SelectedIndex;
        s.DoubleTapVk = flashBox.Vk;
        s.MaxDesktops = (int)numDesk.Value;
        Settings.SetAutostart(chkAuto.Checked);
        s.Save();
        app.SettingsChanged();

        if (!Revalidate()) return;   // duplicate/reserved shortcut: message already shown, shortcuts wait for a fix

        var map = new Dictionary<string, HotkeySpec>();
        foreach (var kv in boxes)
            if (kv.Value.Value != null) map[kv.Key.ToString()] = kv.Value.Value.Clone();

        var old = app.Applied ?? Hk.Defaults(Hk.WIN | Hk.ALT);
        var errs = app.ApplyHotkeys(map);
        if (errs.Count > 0)
        {
            app.ApplyHotkeys(old);   // roll back to what was working
            loading = true;
            foreach (var (act, _) in errs)
                boxes[act].SetValue(old.TryGetValue(act.ToString(), out var prev) ? prev.Clone() : null);
            loading = false;
            Revalidate();
            ShowMessage(string.Join("\n", errs.Select(x => x.msg)) + "\nKept your previous shortcut.", true);
            return;
        }

        s.Hotkeys = map;
        s.Save();
        ShowMessage("Saved automatically.", false);
    }
}
