using System.Runtime.InteropServices;

namespace DesktopSwitcher;

record MonitorInfo(IntPtr Handle, string Key, Rectangle Bounds, Rectangle Work);

// Identifies monitors by their hardware path, which stays the same when a screen is unplugged and plugged back in.
static class Monitors
{
    public static List<MonitorInfo> All()   // left to right
    {
        var handles = new List<IntPtr>();
        Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr m, IntPtr dc, ref Native.RECT r, IntPtr l) => { handles.Add(m); return true; }, IntPtr.Zero);

        var list = new List<MonitorInfo>();
        foreach (var h in handles)
        {
            var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
            if (!Native.GetMonitorInfo(h, ref mi)) continue;
            list.Add(new MonitorInfo(h, HardwareKey(mi.szDevice), ToRect(mi.rcMonitor), ToRect(mi.rcWork)));
        }
        return list.OrderBy(m => m.Bounds.X).ThenBy(m => m.Bounds.Y).ToList();
    }

    public static string KeyOf(IntPtr monitor)
    {
        var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
        return Native.GetMonitorInfo(monitor, ref mi) ? HardwareKey(mi.szDevice) : "";
    }

    // One string that describes which monitors are connected right now.
    public static string Signature() => string.Join("|", All().Select(m => m.Key).OrderBy(k => k, StringComparer.Ordinal));

    static Rectangle ToRect(Native.RECT r) => Rectangle.FromLTRB(r.L, r.T, r.R, r.B);

    static string HardwareKey(string device)
    {
        for (uint i = 0; i < 16; i++)
        {
            var dd = new Native.DISPLAY_DEVICE { cb = Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
            if (!Native.EnumDisplayDevices(device, i, ref dd, 1)) break;                    // 1 = return the device interface path
            if ((dd.StateFlags & 1) != 0 && !string.IsNullOrEmpty(dd.DeviceID)) return dd.DeviceID;   // 1 = active
        }
        return device;
    }
}
