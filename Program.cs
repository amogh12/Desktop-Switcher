namespace DesktopSwitcher;

static class Program
{
    public const string MutexName = "DesktopSwitcher_SingleInstance";

    public static string? StartNote { get; private set; }   // shown once after an update

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--replace") { Updater.Replace(args[1]); return; }
        bool updated = args.Contains("--updated"), failed = args.Contains("--update-failed");

        using var mutex = new Mutex(true, MutexName, out bool first);
        if (!first && (updated || failed)) first = WaitFor(mutex, 15000);   // the previous copy is still closing
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "DesktopSwitcher_ShowSettings");
        if (!first) { showSignal.Set(); return; }   // second launch: just open the running app's settings

        if (updated) StartNote = $"Updated to version {Updater.Current}";
        else if (failed) StartNote = "The update could not be installed. You still have the version you had.";
        else if (Updater.HasPending)
        {
            try { Updater.StartInstall(); return; }   // installs, then starts the app again
            catch (Exception ex) { Log.Error("Installing a waiting update", ex); failed = true; }
        }
        _ = Task.Delay(5000).ContinueWith(_ => Updater.CleanUp(dropPending: failed));

        ApplicationConfiguration.Initialize();
        var app = new Switcher();
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) =>
        {
            try { app.BeginInvoke(new Action(() => app.ShowSettings())); } catch (Exception ex) { Log.Error("Opening settings from a second launch", ex); }
        }, null, -1, false);
        Application.Run(app);
    }

    public static bool WaitFor(Mutex mutex, int ms)
    {
        try { return mutex.WaitOne(ms); }
        catch (AbandonedMutexException) { return true; }   // its owner ended without releasing it: it is ours now
    }
}
