using System.Diagnostics;

namespace DesktopSwitcher;

// Small diagnostic log: %AppData%\DesktopSwitcher\log.txt (capped at 512 KB, repeated messages throttled).
static class Log
{
    static readonly object gate = new();
    static readonly Dictionary<string, long> last = new();

    public static string FilePath => Path.Combine(Paths.Dir, "log.txt");

    public static void Info(string msg) => Write("INFO", msg, null);

    public static void Error(string context, Exception ex) =>
        Write("ERROR", $"{context}: {ex.GetType().Name}: {ex.Message}", context);

    static void Write(string level, string msg, string? key)
    {
        try
        {
            lock (gate)
            {
                long now = Environment.TickCount64;
                key ??= msg;
                if (last.TryGetValue(key, out var t) && now - t < 5000) return;   // don't flood the log
                last[key] = now;
                Directory.CreateDirectory(Paths.Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { }   // logging itself must never throw
    }

    public static bool Open()
    {
        if (!File.Exists(FilePath)) return false;
        Process.Start(new ProcessStartInfo(FilePath) { UseShellExecute = true });
        return true;
    }
}
