using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Tests;

public class GeometryTests
{
    private static MonitorInfo Monitor(int x, int y, int w, int h, double scale) => new(1, "m", new(x, y, w, h), scale, false);

    [Theory]
    [InlineData(0, 0, 1.0)]
    [InlineData(-1920, -2160, 1.0)]
    [InlineData(-2560, 300, 1.25)]
    [InlineData(1920, -1111, 1.5)]
    [InlineData(-3840, -10, 1.75)]
    [InlineData(5, 7, 2.25)]
    public void Pixel_vai_e_volta_em_qualquer_escala(int x, int y, double scale)
    {
        var m = Monitor(x, y, 1000, 800, scale);
        for (int i = 0; i < 1000; i++)
        {
            var p = new PixelPoint(x + i, y + i * 799 / 999);
            var (dx, dy) = m.ToDip(p);
            Assert.Equal(p, m.ToPixel(dx, dy));
        }
    }

    [Fact]
    public void Retangulo_em_150_por_cento_com_origem_negativa()
    {
        var m = Monitor(-1920, -200, 1920, 1080, 1.5);
        Assert.Equal(new DipRect(100, 200, 200, 100), m.ToDip(new PixelRect(-1770, 100, 300, 150)));
    }

    [Fact]
    public void Mesma_area_fisica_em_monitores_de_escalas_diferentes()
    {
        var a = Monitor(0, 0, 1920, 1080, 1);
        var b = Monitor(1920, 0, 2880, 1620, 1.5);
        var sel = new PixelRect(1820, 50, 250, 90); // atravessa a divisa
        var ra = a.ToDip(sel.Intersect(a.Bounds));
        var rb = b.ToDip(sel.Intersect(b.Bounds));
        Assert.Equal(1920, ra.Right);
        Assert.Equal(0, rb.X);
        Assert.Equal(100, ra.Width, 9);
        Assert.Equal(100, rb.Width, 9);
    }

    [Fact]
    public void Limites_virtuais_e_monitor_mais_proximo_no_vao()
    {
        // Mesma disposição do PC de desenvolvimento.
        MonitorInfo[] all = [Monitor(0, 0, 1920, 1080, 1), Monitor(1920, -1711, 1024, 600, 1), Monitor(-1920, -2160, 3840, 2160, 1), Monitor(1920, -1111, 1600, 2560, 1)];
        Assert.Equal(PixelRect.FromEdges(-1920, -2160, 3520, 1449), MonitorLayout.VirtualBounds(all));
        Assert.Same(all[1], MonitorLayout.At(all, new(2500, -1200)));
        Assert.Same(all[0], MonitorLayout.At(all, new(-50, 500)));
        Assert.Same(all[2], MonitorLayout.At(all, new(-1, -1)));
    }

    [Fact]
    public void Intersecao_vazia_quando_apenas_encostam() =>
        Assert.True(new PixelRect(0, 0, 10, 10).Intersect(new(10, 0, 10, 10)).IsEmpty);
}
