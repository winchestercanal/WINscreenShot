using System.Runtime.InteropServices;
using OpenCvSharp;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Imaging.Redaction;

/// <summary>Efeitos sobre um recorte. "region" é a parte do recorte a substituir; o resto serve de contexto.</summary>
internal static class PixelEffects
{
    /// <summary>Desfoque gaussiano. Reduz antes de desfocar: mais rápido e descarta mais detalhe.</summary>
    public static PixelBuffer Blur(PixelBuffer input, PixelRect region, double sigma)
    {
        int factor = Math.Max(1, (int)(sigma / 3));
        using var source = Wrap(input);
        using var small = new Mat();
        using var blurred = new Mat();
        var size = new Size((input.Width + factor - 1) / factor, (input.Height + factor - 1) / factor);
        Cv2.Resize(source, small, size, 0, 0, InterpolationFlags.Area);
        Cv2.GaussianBlur(small, blurred, new Size(0, 0), sigma / factor, sigma / factor, BorderTypes.Replicate);
        Cv2.Resize(blurred, small, new Size(input.Width, input.Height), 0, 0, InterpolationFlags.Linear);
        return Copy(small, region);
    }

    /// <summary>Cada bloco vira a média dos seus pixels.</summary>
    public static PixelBuffer Mosaic(PixelBuffer input, PixelRect region, int block)
    {
        var result = new PixelBuffer(region.Width, region.Height);
        var source = MemoryMarshal.Cast<byte, uint>(input.Data.AsSpan());
        var target = MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan());
        for (int top = 0; top < region.Height; top += block)
            for (int left = 0; left < region.Width; left += block)
            {
                int w = Math.Min(block, region.Width - left), h = Math.Min(block, region.Height - top);
                long r = 0, g = 0, b = 0;
                for (int y = 0; y < h; y++)
                    foreach (uint p in source.Slice((region.Y + top + y) * input.Width + region.X + left, w))
                    {
                        b += p & 255;
                        g += p >> 8 & 255;
                        r += p >> 16 & 255;
                    }
                int n = w * h;
                uint average = 0xFF000000 | (uint)((r + n / 2) / n) << 16 | (uint)((g + n / 2) / n) << 8 | (uint)((b + n / 2) / n);
                for (int y = 0; y < h; y++) target.Slice((top + y) * region.Width + left, w).Fill(average);
            }
        return result;
    }

    public static PixelBuffer Solid(int width, int height, int rgb)
    {
        var result = new PixelBuffer(width, height);
        MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan()).Fill(0xFF000000 | (uint)rgb);
        return result;
    }

    internal static Mat Wrap(PixelBuffer buffer) => Mat.FromPixelData(buffer.Height, buffer.Width, MatType.CV_8UC4, buffer.Data);

    internal static PixelBuffer Copy(Mat mat, PixelRect region)
    {
        var result = new PixelBuffer(region.Width, region.Height);
        for (int y = 0; y < region.Height; y++)
            Marshal.Copy(mat.Ptr(region.Y + y, region.X), result.Data, y * result.Stride, result.Stride);
        return result;
    }
}
