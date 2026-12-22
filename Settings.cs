using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace DesktopSwitcher;

enum Act { SwitchLeft = 1, SwitchRight = 2, MoveLeft = 3, MoveRight = 4, Pin = 5, Overview = 6 }

class HotkeySpec
{
    public uint Mods { get; set; }
    public uint Vk { get; set; }
    public HotkeySpec Clone() => new() { Mods = Mods, Vk = Vk };
}

static class Hk
{
    public const uint ALT = 1, CTRL = 2, SHIFT = 4, WIN = 8;

    public static string Name(Act a) => a switch
    {
        Act.SwitchLeft => "Switch to previous desktop",
        Act.SwitchRight => "Switch to next desktop",
        Act.MoveLeft => "Move window to previous desktop",
        Act.MoveRight => "Move window to next desktop",
        Act.Pin => "Pin / unpin window on all desktops",
        Act.Overview => "Open the overview",
        _ => a.ToString()
    };

    public static HotkeySpec Default(Act a, uint mods) => a switch
    {
        Act.SwitchLeft => new() { Mods = mods, Vk = (uint)Keys.Left },
        Act.SwitchRight => new() { Mods = mods, Vk = (uint)Keys.Right },
        Act.MoveLeft => new() { Mods = mods | SHIFT, Vk = (uint)Keys.Left },
        Act.MoveRight => new() { Mods = mods | SHIFT, Vk = (uint)Keys.Right },
        Act.Overview => new() { Mods = mods, Vk = (uint)Keys.O },
        _ => new() { Mods = mods, Vk = (uint)Keys.P },
    };

    public static Dictionary<string, HotkeySpec> Defaults(uint mods)
    {
        var d = new Dictionary<string, HotkeySpec>();
        foreach (Act a in Enum.GetValues<Act>()) d[a.ToString()] = Default(a, mods);
        return d;
    }

    public static string Format(HotkeySpec h)
    {
        var parts = new List<string>();
        if ((h.Mods & WIN) != 0) parts.Add("Win");
        if ((h.Mods & CTRL) != 0) parts.Add("Ctrl");
        if ((h.Mods & ALT) != 0) parts.Add("Alt");
        if ((h.Mods & SHIFT) != 0) parts.Add("Shift");
        string key = ((Keys)h.Vk).ToString();
        if (key.Length == 2 && key[0] == 'D' && char.IsDigit(key[1])) key = key.Substring(1);
        parts.Add(key);
        return string.Join("+", parts);
    }

    public static string KeyName(int vk) => vk switch
    {
        0xA1 => "Right Shift", 0xA3 => "Right Ctrl", 0xA5 => "Right Alt",
        0x91 => "Scroll Lock", 0x13 => "Pause", 0x2C => "Print Screen", 0x2D => "Insert",
        _ => ((Keys)vk).ToString()
    };

    // Keys allowed for the double-tap flash. Returns a reason if the key must not be used, otherwise null.
    public static string? FlashKeyProblem(int vk)
    {
        if (vk is 0xA0 or 0xA2 or 0xA4) return "Left Shift, Ctrl and Alt are used in too many shortcuts. Use the right-side key instead.";
        if (vk is 0x5B or 0x5C) return "The Windows key opens the Start menu.";
        if (vk is 0xA1 or 0xA3 or 0xA5 or 0x91 or 0x13 or 0x2C or 0x2D) return null;
        if (vk >= 0x70 && vk <= 0x87) return null;   // F1-F24
        return "Pick Right Ctrl, Right Shift, Right Alt, an F-key, Scroll Lock, Pause, Print Screen or Insert (letters would trigger while typing).";
    }

    // True if the combo is one of the "go straight to desktop N" keys (with or without Shift).
    public static bool IsNumberKey(HotkeySpec h, uint numberMods) =>
        numberMods != 0 && h.Vk >= 0x31 && h.Vk <= 0x39 && (h.Mods == numberMods || h.Mods == (numberMods | SHIFT));

    // On many European layouts AltGr (= Ctrl+Alt) plus a number types a character such as @. Those must stay usable.
    public static bool AltGrUsesNumbers()
    {
        var layouts = new IntPtr[32];
        int n = Native.GetKeyboardLayoutList(layouts.Length, layouts);
        for (int i = 0; i < n; i++)
            for (int c = 0x21; c <= 0x180; c++)
            {
                char ch = c == 0x180 ? '\u20AC' : (char)c;
                short r = Native.VkKeyScanEx(ch, layouts[i]);
                if (r == -1) continue;
                int vk = r & 0xFF, state = (r >> 8) & 0xFF;
                if ((state & 6) == 6 && vk >= 0x31 && vk <= 0x39) return true;
            }
        return false;
    }

    // Returns a reason if the combo must not be used, otherwise null.
    public static string? Reserved(HotkeySpec h)
    {
        uint m = h.Mods; var k = (Keys)h.Vk;
        bool win = (m & WIN) != 0, ctrl = (m & CTRL) != 0, alt = (m & ALT) != 0, shift = (m & SHIFT) != 0;
        if (!win && !ctrl && !alt) return "needs at least one of Win, Ctrl or Alt";
        if (alt && !win && !ctrl && (k is Keys.Tab or Keys.F4 or Keys.Escape or Keys.Space)) return "is reserved by Windows";
        if (ctrl && alt && !win && k == Keys.Delete) return "is reserved by Windows (Ctrl+Alt+Del)";
        if (ctrl && shift && !win && !alt && k == Keys.Escape) return "is reserved by Windows (Task Manager)";
        if (ctrl && !win && !alt && !shift && (k is Keys.C or Keys.V or Keys.X or Keys.Z or Keys.Y or Keys.A or Keys.S or Keys.F or Keys.W or Keys.T))
            return "is used by almost every app";
        if (win && !ctrl && !alt && (k is Keys.D or Keys.E or Keys.L or Keys.R or Keys.I or Keys.A or Keys.S or Keys.X or Keys.V or Keys.K or Keys.M or Keys.G or Keys.P
                                      or Keys.Tab or Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.Space))
            return "is a built-in Windows shortcut";
        return null;
    }
}

static class Paths
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DesktopSwitcher");
    public static string Settings => Path.Combine(Dir, "settings.json");
    public static string State => Path.Combine(Dir, "state.json");
}

class Settings
{
    public const int MinCount = 2, MaxCount = 9, DefaultCount = 3, MaxNameLength = 24;   // 9 = one per number key
    const int CurrentSchema = 2;

    public int Schema { get; set; }                    // 0 = written by version 1.0
    public int IndicatorMode { get; set; } = 0;        // 0 = always show number, 1 = flash on double-tap, 2 = off
    public int DoubleTapVk { get; set; } = 0xA3;       // right Ctrl
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public bool? Badges { get; set; }   // legacy
    public int MaxDesktops { get; set; } = DefaultCount;
    public bool WrapAround { get; set; } = true;       // last desktop -> first, first -> last
    public bool RememberLayouts { get; set; } = true;  // bring windows back when a monitor returns
    public int UpdateMode { get; set; } = UpdateManager.Tell;   // 0 = tell me, 1 = automatic, 2 = off
    public DateTime? LastUpdateCheck { get; set; }
    public DateTime? UpdateSnoozedUntil { get; set; }
    public uint? NumberMods { get; set; }              // keys held with 1-9; 0 = off, null = not chosen yet
    public Dictionary<string, string>? Names { get; set; }   // "monitor|desktop" -> custom name
    public Dictionary<string, HotkeySpec>? Hotkeys { get; set; }

    static Settings Fresh() => new() { Schema = CurrentSchema };

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.Settings)) ?? Fresh();
            s.Sanitize();
            return s;
        }
        catch (FileNotFoundException) { return Fresh(); }
        catch (DirectoryNotFoundException) { return Fresh(); }
        catch (Exception ex)
        {
            Log.Error("Reading settings.json (using defaults)", ex);
            return Fresh();
        }
    }

    // Repairs hand-edited or corrupt values so the app always starts in a usable state.
    void Sanitize()
    {
        if (Schema < 2)
        {
            if (MaxDesktops == 9) MaxDesktops = DefaultCount;   // 9 was the old default, not a choice
            if (Hotkeys != null && !Hotkeys.ContainsKey(nameof(Act.Overview)))
            {
                uint mods = Hotkeys.TryGetValue(nameof(Act.SwitchRight), out var right) && right != null ? right.Mods & ~Hk.SHIFT : Hk.WIN | Hk.ALT;
                var o = Hk.Default(Act.Overview, mods);
                if (Hk.Reserved(o) != null) o = Hk.Default(Act.Overview, Hk.WIN | Hk.ALT);
                if (!Hotkeys.Values.Any(h => h != null && h.Mods == o.Mods && h.Vk == o.Vk)) Hotkeys[nameof(Act.Overview)] = o;
            }
            Schema = CurrentSchema;
        }
        MaxDesktops = Math.Clamp(MaxDesktops, MinCount, MaxCount);
        UpdateMode = Math.Clamp(UpdateMode, UpdateManager.Tell, UpdateManager.Off);
        if (NumberMods is uint nm && nm != 0 && nm != (Hk.CTRL | Hk.ALT) && nm != (Hk.WIN | Hk.CTRL | Hk.ALT)) NumberMods = null;
        if (Badges == false) IndicatorMode = 2;   // migrate the old on/off setting
        Badges = null;
        IndicatorMode = Math.Clamp(IndicatorMode, 0, 2);

        var why = Hk.FlashKeyProblem(DoubleTapVk);
        if (why != null)
        {
            Log.Info($"settings.json: invalid double-tap key {DoubleTapVk} ({why}); using Right Ctrl.");
            DoubleTapVk = 0xA3;
        }

        if (Hotkeys == null) return;
        foreach (var key in Hotkeys.Keys.ToList())
        {
            var h = Hotkeys[key];
            if (!Enum.TryParse<Act>(key, out var act) || !Enum.IsDefined(act))
            {
                Log.Info($"settings.json: unknown shortcut \"{key}\" ignored.");
                Hotkeys.Remove(key);
                continue;
            }
            if (h == null || h.Vk == 0 || h.Vk > 254 || (h.Mods & ~0xFu) != 0 || Hk.Reserved(h) != null)
            {
                Log.Info($"settings.json: invalid shortcut for {key}; using the default.");
                Hotkeys[key] = Hk.Default(act, Hk.WIN | Hk.ALT);
            }
        }
    }

    public void Save()
    {
        try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(Paths.Settings, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception ex) { Log.Error("Saving settings.json", ex); }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsAutostart()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("DesktopSwitcher") != null; }
        catch (Exception ex) { Log.Error("Reading the start-with-Windows setting", ex); return false; }
    }

    public static void SetAutostart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (k == null) return;
            if (on) k.SetValue("DesktopSwitcher", "\"" + Environment.ProcessPath + "\"");
            else k.DeleteValue("DesktopSwitcher", false);
        }
        catch (Exception ex) { Log.Error("Changing the start-with-Windows setting", ex); }
    }
}

class SavedWin { public long H { get; set; } public uint Pid { get; set; } public string Cls { get; set; } = ""; }
