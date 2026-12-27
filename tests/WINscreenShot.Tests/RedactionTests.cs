using System.Collections.Immutable;
using System.Diagnostics;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Imaging;
using WINscreenShot.Imaging.Redaction;

namespace WINscreenShot.Tests;

public class RedactionTests(ITestOutputHelper output)
{
    internal static readonly PixelRect Area = new(-200, 100, 400, 240);
    /// <summary>Onde fica o "segredo", em coordenadas da tela.</summary>
    private static readonly RectD Secret = new(-100, 160, 60, 200);

    internal static FrozenScreen Screen(PixelBuffer image, PixelRect bounds) =>
        new([new MonitorFrame(new MonitorInfo(0, "teste", bounds, 1, true), image)]);

    private static PixelBuffer Paint(int w, int h, Func<int, int, (int R, int G, int B)> color)
    {
        var p = new PixelBuffer(w, h);
        for (int y = 0, i = 0; y < h; y++)
            for (int x = 0; x < w; x++, i += 4)
            {
                var (r, g, b) = color(x, y);
                (p.Data[i], p.Data[i + 1], p.Data[i + 2], p.Data[i + 3]) = ((byte)b, (byte)g, (byte)r, 255);
            }
        return p;
    }

    private static bool InSecret(int x, int y) => Secret.Contains(new(x + Area.X, y + Area.Y)) && x + Area.X < Secret.Right && y + Area.Y < Secret.Bottom;

    /// <summary>Fundo com "letras" listradas dentro do segredo.</summary>
    private static PixelBuffer WithSecret(Func<int, int, (int, int, int)> background, int seed = 3) =>
        Paint(Area.Width, Area.Height, (x, y) => InSecret(x, y) && (x * seed / 4 + y / 3) % 2 == 0 ? (10, 10, 10) : background(x, y));

    private static (int, int, int) White(int x, int y) => (245, 245, 245);
    private static (int, int, int) Gradient(int x, int y) => (40 + x / 4, 90 + y / 3, 200 - x / 5);
    private static (int, int, int) Texture(int x, int y) => (120 + (int)(50 * Math.Sin(x / 5.0)), 120 + (int)(50 * Math.Cos(y / 6.0)), 90 + (x * 7 + y * 13) % 23);

    private static BoxAnnotation Box(ToolKind kind, RectD box, double size = 12, int color = 0) => new(Guid.NewGuid(), kind, new(color, size), 1, box);

    private static RedactionPatch Apply(PixelBuffer image, params Annotation[] items) => new RedactionLayer(Screen(image, Area)).Update(items)[items[^1].Id];

    private static int MaxError(RedactionPatch patch, Func<int, int, (int R, int G, int B)> expected)
    {
        int worst = 0;
        for (int y = 0; y < patch.Area.Height; y++)
            for (int x = 0; x < patch.Area.Width; x++)
            {
                var c = patch.Pixels[x, y];
                var e = expected(x + patch.Area.X - Area.X, y + patch.Area.Y - Area.Y);
                worst = Math.Max(worst, Math.Max(Math.Abs(c.R - e.R), Math.Max(Math.Abs(c.G - e.G), Math.Abs(c.B - e.B))));
            }
        return worst;
    }

    [Fact]
    public void Tarja_cobre_exatamente_a_area()
    {
        var p = Apply(WithSecret(White), Box(ToolKind.Bar, new(-100.4, 160.2, 59.5, 199.9), color: 0x102030));
        Assert.Equal(PixelRect.FromEdges(-101, 160, 60, 200), p.Area);
        Assert.Equal(0, MaxError(p, (_, _) => (0x10, 0x20, 0x30)));
    }

    [Fact]
    public void Mosaico_deixa_cada_bloco_com_uma_cor()
    {
        var p = Apply(WithSecret(Texture), Box(ToolKind.Mosaic, Secret, 14));
        for (int y = 0; y < p.Area.Height; y++)
            for (int x = 0; x < p.Area.Width; x++)
                Assert.Equal(p.Pixels[x / 14 * 14, y / 14 * 14], p.Pixels[x, y]);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(40)]
    public void Desfoque_apaga_o_contraste_do_texto_e_mantem_fundo_liso(double intensity)
    {
        static int Contrast(PixelBuffer p, int row)
        {
            var values = Enumerable.Range(0, p.Width).Select(x => (int)p[x, row].G).ToList();
            return values.Zip(values.Skip(1)).Max(v => Math.Abs(v.First - v.Second));
        }
        var secret = WithSecret(White);
        Assert.Equal(235, Contrast(secret, 80));
        Assert.InRange(Contrast(Apply(secret, Box(ToolKind.Blur, Secret, intensity)).Pixels, 20), 0, 45);
        Assert.Equal(0, MaxError(Apply(WithSecret(White), Box(ToolKind.Blur, new(100, 280, 190, 330), Math.Min(intensity, 12))), White));
    }

    [Fact]
    public void Borracha_em_fundo_liso_usa_a_cor_exata_mesmo_com_texto_na_borda()
    {
        // Linha preta atravessando a borda: 8% do anel.
        var image = WithSecret((x, y) => y is > 75 and < 84 ? (0, 0, 0) : White(x, y));
        Assert.Equal(0, MaxError(Apply(image, Box(ToolKind.Eraser, Secret)), White));
    }

    [Fact]
    public void Borracha_em_degrade_interpola()
    {
        var image = WithSecret((x, y) => x is > 150 and < 156 ? (255, 255, 0) : Gradient(x, y));
        Assert.InRange(MaxError(Apply(image, Box(ToolKind.Eraser, Secret)), Gradient), 0, 2);
    }

    public static TheoryData<string, EraseMethod> Methods => new()
    {
        { "liso", EraseMethod.Flat }, { "degrade", EraseMethod.Gradient }, { "textura", EraseMethod.Texture }, { "dois", EraseMethod.Texture },
    };

    [Theory]
    [MemberData(nameof(Methods))]
    public void Borracha_escolhe_o_metodo(string name, EraseMethod expected)
    {
        Func<int, int, (int, int, int)> background = name switch
        {
            "liso" => White,
            "degrade" => Gradient,
            "textura" => Texture,
            _ => (x, _) => x < 160 ? (250, 250, 250) : (30, 60, 120),
        };
        Assert.Equal(expected, MagicEraser.Erase(WithSecret(background), new(100, 60, 160, 40), null).Method);
    }

    [Fact]
    public void Borracha_em_textura_fica_parecida_com_o_fundo()
    {
        var p = Apply(WithSecret(Texture), Box(ToolKind.Eraser, Secret));
        var colors = Enumerable.Range(0, p.Area.Width * p.Area.Height).Select(i => (int)p.Pixels.Data[i * 4 + 1]).ToList();
        // Só as bordas são conhecidas: o preenchimento tem de ficar entre as cores logo acima e logo abaixo.
        var border = new[] { 56, 57, 58, 59, 100, 101, 102, 103 }.Select(y => Texture(0, y).Item2).ToList();
        Assert.InRange(colors.Average(), border.Min(), border.Max());
        Assert.True(colors.Min() > 40, "o texto escuro vazou");
    }

    public static TheoryData<ToolKind, bool, bool> Hiding()
    {
        var data = new TheoryData<ToolKind, bool, bool>();
        foreach (var kind in new[] { ToolKind.Bar, ToolKind.Eraser })
            foreach (bool brush in new[] { false, true })
                foreach (bool textured in new[] { false, true })
                    data.Add(kind, brush, textured);
        return data;
    }

    /// <summary>Se dois segredos diferentes geram o mesmo resultado, nada do segredo está na imagem.</summary>
    [Theory]
    [MemberData(nameof(Hiding))]
    public void Tarja_e_borracha_exportam_o_mesmo_arquivo_para_segredos_diferentes(ToolKind kind, bool brush, bool textured)
    {
        var style = new ToolStyle(0, 1, false, brush, 60);
        Annotation hide = brush
            ? new StrokeAnnotation(Guid.NewGuid(), kind, style, 1, ImmutableList.Create<PointD>(new(-110, 180), new(70, 180)))
            : new BoxAnnotation(Guid.NewGuid(), kind, style, 1, Secret.Inflate(2));
        var arrow = new LineAnnotation(Guid.NewGuid(), ToolKind.Arrow, new(0xFF0000, 4), 1, new(-150, 300), new(-20, 180));
        byte[] Export(int seed)
        {
            var image = WithSecret(textured ? Texture : White, seed);
            return ImageExporter.Encode(Compose(image, hide, arrow), Core.Settings.ImageFormat.Png);
        }
        Assert.Equal(Export(3), Export(5));
    }

    [Fact]
    public void Efeito_sobre_tarja_nao_revela_o_que_ela_cobre()
    {
        var bar = Box(ToolKind.Bar, Secret);
        foreach (var kind in new[] { ToolKind.Blur, ToolKind.Mosaic, ToolKind.Eraser })
        {
            var over = Box(kind, new(-120, 150, 20, 190));
            Assert.Equal(Apply(WithSecret(White, 3), bar, over).Pixels.Data, Apply(WithSecret(White, 5), bar, over).Pixels.Data);
        }
    }

    [Fact]
    public void Exportacao_preserva_tudo_fora_da_area_ocultada()
    {
        var image = WithSecret(Texture);
        var result = Compose(image, Box(ToolKind.Blur, Secret));
        for (int y = 0; y < Area.Height; y++)
            for (int x = 0; x < Area.Width; x++)
                if (!InSecret(x, y)) Assert.Equal(image[x, y], result[x, y]);
    }

    [Fact]
    public void Area_na_borda_da_tela_ou_fora_dela_nao_falha()
    {
        var image = WithSecret(Texture);
        foreach (var kind in new[] { ToolKind.Blur, ToolKind.Mosaic, ToolKind.Bar, ToolKind.Eraser })
        {
            foreach (var box in new RectD[] { new(-300, 0, 500, 500), new(-200, 100, -199, 101), new(150, 300, 260, 400), new(-200, 100, 200, 340) })
            {
                Exception? error = null;
                var layer = new RedactionLayer(Screen(image, Area), e => error = e);
                Assert.Single(layer.Update([Box(kind, box)]));
                Assert.Null(error);
            }
            Assert.Empty(new RedactionLayer(Screen(image, Area)).Update([Box(kind, new(900, 900, 950, 950))]));
        }
    }

    [Fact]
    public void Recalcula_so_o_que_mudou()
    {
        var layer = new RedactionLayer(Screen(WithSecret(Texture), Area));
        var blur = Box(ToolKind.Blur, Secret);
        var far = Box(ToolKind.Mosaic, new(120, 280, 180, 320));
        var first = layer.Update([blur, far]);
        var bar = Box(ToolKind.Bar, new(-150, 150, -90, 190));
        var second = layer.Update([bar, blur, far]);
        Assert.Same(first[far.Id], second[far.Id]);
        Assert.NotSame(first[blur.Id], second[blur.Id]); // a tarja abaixo mudou o que o desfoque enxerga
        Assert.Same(second[blur.Id], layer.Update([bar, blur, far])[blur.Id]);
    }

    [Fact]
    public void Pincel_e_retangulo_viram_objetos_e_o_estilo_antigo_carrega()
    {
        var e = AnnotationTests.Editor();
        e.SelectTool(ToolKind.Blur);
        e.PointerDown(new(0, 0), 1, true, false);
        e.PointerMove(new(50, 40), false);
        e.PointerUp();
        Assert.IsType<BoxAnnotation>(e.Visible[0]);
        Assert.NotNull(e.ObjectAt(new(25, 20), 1)); // pega pelo meio
        e.SetStyle(e.CurrentStyle! with { Brush = true, BrushSize = 40 });
        Assert.Null(e.SelectedId);
        e.PointerDown(new(200, 200), 1, true, false);
        e.PointerMove(new(260, 200), false);
        e.PointerUp();
        Assert.Equal(40, Assert.IsType<StrokeAnnotation>(e.Visible[1]).Thickness);
        Assert.False(((BoxAnnotation)e.Visible[0]).Style.Brush);

        var old = System.Text.Json.JsonSerializer.Deserialize<ToolStyle>("""{"Color":1,"Size":5,"Fill":true}""")!;
        Assert.Equal(new ToolStyle(1, 5, true), old);
    }

    [Fact]
    public void Tempos_em_tela_4k()
    {
        var big = Paint(3840, 2160, (x, y) => ((x * 7 + y * 3) % 256, (x ^ y) & 255, (int)(127 + 100 * Math.Sin(x / 9.0 + y / 7.0))));
        var bounds = new PixelRect(0, 0, 3840, 2160);
        RedactionLayer.WarmUp();
        foreach (var (kind, box) in new[]
        {
            (ToolKind.Blur, new RectD(0, 0, 3840, 2160)), (ToolKind.Mosaic, new(0, 0, 3840, 2160)), (ToolKind.Blur, new(500, 500, 1100, 700)),
            (ToolKind.Eraser, new(500, 500, 800, 540)), (ToolKind.Eraser, new(500, 500, 1100, 900)), (ToolKind.Eraser, new(300, 300, 3300, 1900)),
        })
        {
            var layer = new RedactionLayer(Screen(big, bounds));
            long start = Stopwatch.GetTimestamp();
            layer.Update([Box(kind, box)]);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            output.WriteLine($"{kind} {box.Width}x{box.Height}: {ms:0} ms");
            Assert.True(ms < 2000);
        }
    }

    internal static PixelBuffer Compose(PixelBuffer image, params Annotation[] items)
    {
        PixelBuffer? result = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = AnnotationRenderer.Compose(image, Area, items, new RedactionLayer(Screen(image, Area))); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        return result!;
    }
}
