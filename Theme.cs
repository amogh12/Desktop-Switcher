using Microsoft.Win32;

namespace DesktopSwitcher;

// Colors that follow Settings > Personalization > Colors > "Choose your default app mode".
static class Theme
{
    public static bool Dark { get; private set; } = ReadDark();

    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static Color Page => Pick(246, 32);
    public static Color Nav => Pick(236, 25);
    public static Color Card => Pick(255, 43);
    public static Color Line => Pick(218, 64);
    public static Color Input => Pick(255, 56);
    public static Color Button => Pick(250, 58);
    public static Color Hover => Pick(226, 72);
    public static Color Text => Pick(26, 242);
    public static Color Muted => Pick(95, 172);
    public static Color SwitchOff => Pick(150, 112);
    public static Color Bad => Dark ? Color.FromArgb(104, 40, 40) : Color.MistyRose;
    public static Color Error => Dark ? Color.FromArgb(255, 140, 140) : Color.Firebrick;
    public static Color Good => Dark ? Color.FromArgb(120, 210, 150) : Color.FromArgb(28, 122, 72);

    static Color Pick(int light, int dark) { int v = Dark ? dark : light; return Color.FromArgb(v, v, v); }

    // Reads the Windows setting again. Returns true if it changed.
    public static bool Refresh()
    {
        bool now = ReadDark();
        if (now == Dark) return false;
        Dark = now;
        return true;
    }

    static bool ReadDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int light && light == 0;
        }
        catch (Exception ex) { Log.Error("Reading the Windows theme", ex); return false; }
    }

    public static void ApplyTitleBar(IntPtr window)
    {
        int on = Dark ? 1 : 0;
        Native.DwmSetWindowAttribute(window, 20, ref on, 4);   // 20 = dark title bar
    }

    public static void ApplyScrollBars(IntPtr window) => Native.SetWindowTheme(window, Dark ? "DarkMode_Explorer" : "Explorer", null);
}
