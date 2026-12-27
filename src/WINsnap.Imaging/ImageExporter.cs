using System.Windows.Media;
using System.Windows.Media.Imaging;
using WINsnap.Core.Imaging;
using WINsnap.Core.Settings;

namespace WINsnap.Imaging;

/// <summary>Codifica apenas os pixels finais, sem metadados.</summary>
public static class ImageExporter
{
    private const int JpegQuality = 92;

    public static BitmapSource ToBitmapSource(PixelBuffer buffer)
    {
        var bitmap = BitmapSource.Create(buffer.Width, buffer.Height, 96, 96, PixelFormats.Bgr32, null, buffer.Data, buffer.Stride);
        bitmap.Freeze();
        return bitmap;
    }

    public static byte[] Encode(PixelBuffer buffer, ImageFormat format)
    {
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

    public static string Extension(ImageFormat format) => format == ImageFormat.Jpeg ? ".jpg" : ".png";

    public static ImageFormat FormatFromPath(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" ? ImageFormat.Jpeg : ImageFormat.Png;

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
