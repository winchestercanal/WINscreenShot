using System.Runtime.InteropServices;
using WINsnap.Core.Geometry;
using static WINsnap.Capture.NativeMethods;

namespace WINsnap.Capture;

public static class WindowFinder
{
    private const int ExtendedStyle = -20, ExtendedFrameBounds = 9, Cloaked = 14;
    private const long ExTransparent = 0x20;

    /// <summary>Retângulos das janelas visíveis de outros apps, da frente para trás.</summary>
    public static unsafe IReadOnlyList<PixelRect> GetWindows()
    {
        var list = new List<PixelRect>();
        var handle = GCHandle.Alloc(list);
        try { EnumWindows(&OnWindow, GCHandle.ToIntPtr(handle)); }
        finally { handle.Free(); }
        return list;
    }

    [UnmanagedCallersOnly]
    private static unsafe int OnWindow(nint hwnd, nint data)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return 1;
        if ((GetWindowLongPtr(hwnd, ExtendedStyle) & ExTransparent) != 0) return 1; // deixa cliques passarem
        if (DwmGetWindowAttributeInt(hwnd, Cloaked, out int cloaked, 4) == 0 && cloaked != 0) return 1;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid == Environment.ProcessId) return 1;

        char* buffer = stackalloc char[64];
        var name = new ReadOnlySpan<char>(buffer, GetClassName(hwnd, buffer, 64));
        if (name is "Progman" or "WorkerW") return 1; // área de trabalho: usa o monitor inteiro

        if (DwmGetWindowAttribute(hwnd, ExtendedFrameBounds, out var r, sizeof(RECT)) != 0) return 1;
        var rect = PixelRect.FromEdges(r.Left, r.Top, r.Right, r.Bottom);
        if (rect.Width >= 8 && rect.Height >= 8)
            ((List<PixelRect>)GCHandle.FromIntPtr(data).Target!).Add(rect);
        return 1;
    }
}
