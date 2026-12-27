using System.ComponentModel;
using System.Runtime.InteropServices;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using static WINscreenShot.Capture.NativeMethods;

namespace WINscreenShot.Capture;

public static class GdiCapturer
{
    private const uint SrcCopyWithLayered = 0x00CC0020 | 0x40000000;

    public static PixelBuffer Capture(MonitorInfo monitor)
    {
        var b = monitor.Bounds;
        nint screen = GetDC(0), memory = 0, bitmap = 0, old = 0;
        try
        {
            memory = CreateCompatibleDC(screen);
            var info = new BITMAPINFOHEADER { Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = b.Width, Height = -b.Height, Planes = 1, BitCount = 32 };
            bitmap = CreateDIBSection(screen, ref info, 0, out nint bits, 0, 0);
            if (memory == 0 || bitmap == 0) throw new InvalidOperationException("O GDI não conseguiu criar a imagem.");
            old = SelectObject(memory, bitmap);
            if (!BitBlt(memory, 0, 0, b.Width, b.Height, screen, b.X, b.Y, SrcCopyWithLayered)) throw new Win32Exception();
            var buffer = new PixelBuffer(b.Width, b.Height);
            Marshal.Copy(bits, buffer.Data, 0, buffer.Data.Length);
            for (int i = 3; i < buffer.Data.Length; i += 4) buffer.Data[i] = 255;
            return buffer;
        }
        finally
        {
            if (old != 0) SelectObject(memory, old);
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }
}
