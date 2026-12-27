using System.Windows.Media.Imaging;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Settings;
using WINscreenShot.Imaging;

namespace WINscreenShot.Tests;

public class ImagingTests
{
    private static MonitorFrame Solid(PixelRect r, double scale, byte b, byte g, byte red, byte alpha = 255)
    {
        var p = new PixelBuffer(r.Width, r.Height);
        for (int i = 0; i < p.Data.Length; i += 4) (p.Data[i], p.Data[i + 1], p.Data[i + 2], p.Data[i + 3]) = (b, g, red, alpha);
        return new(new(1, "m", r, scale, false), p);
    }

    [Fact]
    public void Recorte_atravessa_monitores_com_dpi_misto_e_vao_fica_preto()
    {
        var screen = new FrozenScreen([Solid(new(-20, 0, 20, 10), 1, 1, 2, 3), Solid(new(0, 5, 30, 10), 1.5, 10, 20, 30, alpha: 0)]);
        var c = screen.Crop(PixelRect.FromEdges(-2, 0, 3, 12));
        Assert.Equal((5, 12), (c.Width, c.Height));
        Assert.Equal(new PixelColor(3, 2, 1), c[0, 0]);
        Assert.Equal(new PixelColor(0, 0, 0), c[2, 0]);
        Assert.Equal(new PixelColor(30, 20, 10), c[2, 5]);
        Assert.Equal(new PixelColor(0, 0, 0), c[0, 11]);
        Assert.All(Enumerable.Range(0, 60), i => Assert.Equal(255, c.Data[i * 4 + 3]));
    }

    [Fact]
    public void Cor_fora_dos_monitores_e_nula()
    {
        var s = new FrozenScreen([Solid(new(-5, -5, 5, 5), 1, 1, 2, 3)]);
        Assert.Equal("#030201", s.ColorAt(new(-1, -1)).ToString());
        Assert.Null(s.ColorAt(new(0, 0)));
    }

    private static PixelBuffer Noise(int w, int h)
    {
        var p = new PixelBuffer(w, h);
        new Random(7).NextBytes(p.Data);
        for (int i = 3; i < p.Data.Length; i += 4) p.Data[i] = 255;
        return p;
    }

    [Fact]
    public void Png_preserva_cada_pixel_e_nao_tem_metadados_nem_alfa()
    {
        var p = Noise(37, 21);
        var png = ImageExporter.Encode(p, ImageFormat.Png);
        var frame = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var bgr = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var data = new byte[p.Data.Length];
        bgr.CopyPixels(data, p.Stride, 0);
        Assert.Equal(p.Data, data);

        string[] allowed = ["IHDR", "sRGB", "gAMA", "pHYs", "PLTE", "IDAT", "IEND"];
        Assert.All(PngChunks(png), c => Assert.Contains(c, allowed));
        Assert.Equal(2, png[25]); // RGB, sem canal alfa que pudesse esconder pixels
    }

    private static IEnumerable<string> PngChunks(byte[] png)
    {
        for (int i = 8; i < png.Length;)
        {
            int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(i));
            yield return System.Text.Encoding.ASCII.GetString(png, i + 4, 4);
            i += length + 12;
        }
    }

    [Fact]
    public void Recorte_exportado_nao_carrega_pixels_de_fora()
    {
        var screen = new FrozenScreen([Solid(new(0, 0, 100, 100), 1, 9, 9, 9)]);
        for (int x = 50; x < 100; x++) screen.Frames[0].Pixels.Data[x * 4] = 200;
        var crop = screen.Crop(new(0, 0, 50, 100));
        Assert.Equal(50 * 100 * 4, crop.Data.Length);
        Assert.DoesNotContain((byte)200, crop.Data);
    }

    [Fact]
    public void Dib_fica_de_baixo_para_cima()
    {
        var p = Noise(3, 2);
        var dib = ImageExporter.ToDib(p);
        Assert.Equal(40 + 24, dib.Length);
        Assert.Equal(p.Data[12..24], dib[40..52]);
        Assert.Equal(p.Data[0..12], dib[52..64]);
    }

    private static byte[] Map(float white, params float[] rgb)
    {
        var src = new ushort[4];
        for (int i = 0; i < 3; i++) src[i] = BitConverter.HalfToUInt16Bits((Half)rgb[i]);
        var dst = new byte[4];
        new HdrToneMapper(white).ConvertRow(src, dst);
        return dst;
    }

    [Theory]
    [InlineData(80)]
    [InlineData(200)]
    [InlineData(480)]
    public void Hdr_mantem_branco_e_cinza_iguais_ao_sdr(float white)
    {
        float w = white / 80;
        Assert.Equal([255, 255, 255, 255], Map(white, w, w, w));
        Assert.Equal([0, 0, 0, 255], Map(white, 0, 0, 0));
        float gray = 0.21586f * w; // sRGB 128
        var g = Map(white, gray, gray, gray);
        Assert.InRange(g[0], 127, 129);
    }

    [Fact]
    public void Hdr_realce_preserva_matiz_e_cor_fora_da_gama_nao_estoura()
    {
        Assert.Equal([0, 0, 255, 255], Map(200, 12, 0, 0));
        Assert.Equal([255, 255, 255, 255], Map(200, 50, 50, 50));
        Assert.Equal([0, 255, 0, 255], Map(80, -0.4f, 1, -0.1f));
        Assert.Equal([0, 0, 0, 255], Map(80, float.NaN, 0, 0));
    }
}
