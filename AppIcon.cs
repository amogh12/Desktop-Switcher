namespace DesktopSwitcher;

static class AppIcon
{
    // Loads the embedded icon at the size Windows wants (picks the best match from the multi-size .ico).
    public static Icon Load(Size size)
    {
        try
        {
            using var st = typeof(AppIcon).Assembly.GetManifestResourceStream("icon.ico");
            if (st != null) return new Icon(st, size);
        }
        catch (Exception ex) { Log.Error("Loading the app icon", ex); }
        return SystemIcons.Application;
    }
}
