namespace DesktopSwitcher;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "DesktopSwitcher_SingleInstance", out bool first);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "DesktopSwitcher_ShowSettings");
        if (!first) { showSignal.Set(); return; }   // second launch: just open the running app's settings

        ApplicationConfiguration.Initialize();
        var app = new Switcher();
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) =>
        {
            try { app.BeginInvoke(new Action(() => app.ShowSettings())); } catch (Exception ex) { Log.Error("Opening settings from a second launch", ex); }
        }, null, -1, false);
        Application.Run(app);
    }
}
