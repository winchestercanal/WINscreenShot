using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.Imaging;

/// <summary>Codifica apenas os pixels finais, sem metadados.</summary>
public static class ImageExporter
{
    /// <summary>Acima de 100 o WebP não perde nada: letras ficam nítidas e o arquivo ainda é menor que o PNG.</summary>
    private const int JpegQuality = 92, WebpLossless = 101;

    public static BitmapSource ToBitmapSource(PixelBuffer buffer)
    {
        var bitmap = BitmapSource.Create(buffer.Width, buffer.Height, 96, 96, PixelFormats.Bgr32, null, buffer.Data, buffer.Stride);
        bitmap.Freeze();
        return bitmap;
    }

    public static byte[] Encode(PixelBuffer buffer, ImageFormat format)
    {
        if (format == ImageFormat.Webp) return EncodeWebp(buffer);
        BitmapEncoder encoder = format switch
        {
            ImageFormat.Png => new PngBitmapEncoder(),
            ImageFormat.Jpeg => new JpegBitmapEncoder { QualityLevel = JpegQuality },
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
        encoder.Frames.Add(BitmapFrame.Create(ToBitmapSource(buffer), null, null, null));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public static string Extension(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => ".jpg",
        ImageFormat.Webp => ".webp",
        _ => ".png",
    };

    public static ImageFormat FormatFromPath(string path) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => ImageFormat.Jpeg,
            ".webp" => ImageFormat.Webp,
            _ => ImageFormat.Png,
        };

    private static byte[] EncodeWebp(PixelBuffer buffer)
    {
        using var source = Mat.FromPixelData(buffer.Height, buffer.Width, MatType.CV_8UC4, buffer.Data);
        using var opaque = new Mat();
        Cv2.CvtColor(source, opaque, ColorConversionCodes.BGRA2BGR);
        Cv2.ImEncode(".webp", opaque, out var bytes, new ImageEncodingParam(ImwriteFlags.WebPQuality, WebpLossless));
        return bytes;
    }

    /// <summary>Monta um bloco CF_DIB: cabeçalho de 40 bytes e linhas de baixo para cima.</summary>
    public static byte[] ToDib(PixelBuffer buffer)
    {
        const int header = 40;
        var dib = new byte[header + buffer.Data.Length];
        using (var w = new BinaryWriter(new MemoryStream(dib)))
        {
            w.Write(header); w.Write(buffer.Width); w.Write(buffer.Height);
            w.Write((short)1); w.Write((short)32);
            w.Write(0); w.Write(buffer.Data.Length);
            w.Write(3780); w.Write(3780); w.Write(0); w.Write(0);
        }
        for (int y = 0; y < buffer.Height; y++)
            Buffer.BlockCopy(buffer.Data, y * buffer.Stride, dib, header + (buffer.Height - 1 - y) * buffer.Stride, buffer.Stride);
        return dib;
    }
}
