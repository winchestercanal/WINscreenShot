using System.Runtime.InteropServices;
using WINscreenShot.Core.Geometry;
using static WINscreenShot.Capture.NativeMethods;

namespace WINscreenShot.Capture;

public static class MonitorEnumerator
{
    public static unsafe IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        var handle = GCHandle.Alloc(list);
        try { EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        return list;
    }

    [UnmanagedCallersOnly]
    private static unsafe int OnMonitor(nint monitor, nint dc, RECT* rect, nint data)
    {
        var list = (List<MonitorInfo>)GCHandle.FromIntPtr(data).Target!;
        var info = new MONITORINFOEX { Size = sizeof(MONITORINFOEX) };
        if (!GetMonitorInfo(monitor, ref info)) return 1;
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        var m = info.Monitor;
        list.Add(new(monitor, new string(info.Device), PixelRect.FromEdges(m.Left, m.Top, m.Right, m.Bottom), scale, (info.Flags & 1) != 0));
        return 1;
    }
}
