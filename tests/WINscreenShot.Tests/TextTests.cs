using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Ocr;

namespace WINscreenShot.Tests;

public class ViewportTests
{
    private static readonly MonitorInfo Left = new(1, "a", new(-1920, -200, 1920, 1080), 1.5, false), Main = new(2, "b", new(0, 0, 1000, 800), 1, true);

    [Fact]
    public void Zoom_mantem_o_pixel_sob_o_mouse()
    {
        var v = new Viewport();
        var mouse = new PixelPoint(-700, 300);
        for (int i = 0; i < 12; i++)
        {
            v.Step(Left, mouse, 1);
            var p = v.ToImage(mouse);
            Assert.InRange(p.X, -701, -699);
            Assert.InRange(p.Y, 299, 301);
        }
        Assert.Equal(16, v.Zoom);
        v.Step(Left, mouse, -99);
        Assert.False(v.IsZoomed);
        Assert.Equal(mouse, v.ToImage(mouse));
    }

    [Fact]
    public void Imagem_ampliada_nunca_sai_do_monitor()
    {
        var v = new Viewport();
        v.Step(Main, new(999, 799), 2);
        v.BeginPan(new(500, 400));
        v.PanTo(new(-9000, -9000));
        Assert.Equal(new PixelPoint(500, 400), v.Origin);
        v.PanTo(new(9000, 9000));
        Assert.Equal(new PixelPoint(0, 0), v.Origin);
    }

    [Fact]
    public void Conversao_para_dip_acompanha_o_zoom_so_no_monitor_ampliado()
    {
        var v = new Viewport();
        v.Step(Left, new(-1920, -200), 2);
        var r = v.For(Left, 1.5).ToDip(new PixelRect(-1910, -190, 30, 15));
        Assert.Equal(10 * 2 / 1.5, r.X, 6);
        Assert.Equal(30 * 2 / 1.5, r.Width, 6);
        Assert.Equal(Main, v.For(Main, 1));
    }

    [Fact]
    public void Desenhar_com_zoom_grava_em_pixels_da_imagem()
    {
        var s = TextModeTests.Session();
        s.Edit(a => a.SelectTool(ToolKind.Mosaic));
        s.Zoom(new(100, 100), 4);
        Assert.Equal(4, s.View.Zoom);
        s.PointerDown(new(100, 100));
        s.PointerMove(new(180, 140));
        s.PointerUp(new(180, 140));
        var b = Assert.Single(s.Annotations.Visible).Bounds;
        Assert.Equal((20, 10), ((int)Math.Round(b.Width), (int)Math.Round(b.Height)));
        Assert.InRange(b.Left, 99, 101);
        while (s.View.IsZoomed) Assert.True(s.Escape());
        Assert.Single(s.Annotations.Visible);
    }

    [Fact]
    public void Sem_selecao_o_scroll_nao_amplia()
    {
        var s = TextModeTests.Session(select: false);
        s.Zoom(new(100, 100), 1);
        Assert.False(s.View.IsZoomed);
    }
}

public class TextModeTests
{
    internal static OverlaySession Session(bool select = true, bool textCapture = false)
    {
        var screen = new FrozenScreen([new(new(1, "m", new(0, 0, 800, 600), 1, true), new PixelBuffer(800, 600))]);
        var s = new OverlaySession(screen, [], new(5, 5), AnnotationTests.Editor()) { IsTextCapture = textCapture };
        if (select) Drag(s, new(20, 20), new(700, 500));
        return s;
    }

    private static void Drag(OverlaySession s, PixelPoint from, PixelPoint to)
    {
        s.PointerDown(from);
        s.PointerMove(new((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        s.PointerMove(to);
        s.PointerUp(to);
    }

    private static OcrResult Page()
    {
        OcrLine Line(double y, params string[] words) => new([.. words.Select((w, i) => new OcrWord(w, new(100 + i * 60, y, 150 + i * 60, y + 20)))]);
        return new([Line(100, "um", "dois", "três"), Line(140, "quatro", "cinco"), Line(180, "seis")]);
    }

    [Fact]
    public void Arrasto_seleciona_na_ordem_de_leitura_e_preserva_linhas()
    {
        var t = new TextSelection(Page());
        t.Begin(new(170, 110));
        t.Extend(new(120, 150));
        Assert.Equal($"dois três{Environment.NewLine}quatro", t.Text);
        Assert.Equal(2, t.SelectedAreas.Count());
        t.Begin(new(120, 150)); // para trás dá no mesmo
        t.Extend(new(170, 110));
        Assert.Equal($"dois três{Environment.NewLine}quatro", t.Text);
        t.SelectAll();
        Assert.Equal(Page().Text, t.Text);
    }

    [Fact]
    public void Clique_limpa_e_duplo_clique_pega_a_palavra()
    {
        var t = new TextSelection(Page());
        t.SelectWordAt(new(230, 110));
        Assert.Equal("três", t.Text);
        t.SelectWordAt(new(500, 400));
        Assert.False(t.HasSelection);
        t.SelectAll();
        t.Begin(new(110, 110));
        t.Extend(new(111, 110));
        Assert.False(t.HasSelection);
        var empty = new TextSelection(OcrResult.Empty);
        empty.Begin(new(0, 0));
        empty.Extend(new(50, 50));
        empty.SelectAll();
        empty.SelectWordAt(new(1, 1));
        Assert.Equal("", empty.Text);
    }

    [Fact]
    public void Modo_texto_seleciona_palavras_em_vez_de_mover_a_area()
    {
        var s = Session();
        int reads = 0;
        s.TextNeeded += () => { reads++; s.SetText(new TextSelection(Page())); };
        var area = s.Selection;
        s.ToggleTextMode();
        Drag(s, new(110, 110), new(230, 112));
        Assert.Equal("um dois três", s.Text!.Text);
        Assert.Equal((area, 1), (s.Selection, reads));
        Assert.True(s.Escape());
        Assert.False(s.Text!.HasSelection);
        Assert.True(s.Escape());
        Assert.False(s.TextMode);
        Assert.False(s.Escape());
    }

    [Fact]
    public void Mudar_a_area_le_de_novo_e_ferramenta_sai_do_modo_texto()
    {
        var s = Session();
        int reads = 0;
        s.TextNeeded += () => reads++;
        s.ToggleTextMode();
        Drag(s, new(700, 500), new(600, 400));
        Assert.Equal(2, reads);
        s.Edit(a => a.SelectTool(ToolKind.Blur));
        Assert.False(s.TextMode);
    }

    [Fact]
    public void Captura_de_texto_avisa_quando_a_area_e_definida()
    {
        var s = Session(select: false, textCapture: true);
        int chosen = 0;
        s.TextAreaChosen += () => chosen++;
        s.ColorPicked += _ => Assert.Fail("não deve copiar cor");
        s.PointerDown(new(50, 50));
        s.PointerUp(new(50, 50));
        Assert.Equal(1, chosen);
        Assert.NotNull(s.Selection);
        Assert.False(s.ShowToolbar);
    }
}

public class OcrTests
{
    private static PixelBuffer Draw(string text, double size, bool dark)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(dark ? Brushes.Black : Brushes.White, null, new Rect(0, 0, 600, 200));
            dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, dark ? Brushes.White : Brushes.Black, 1), new Point(40, 30));
        }
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(600, 200, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var image = new PixelBuffer(600, 200);
        bitmap.CopyPixels(image.Data, 600 * 4, 0);
        return image;
    }

    [Theory]
    [InlineData(13, false)]
    [InlineData(13, true)]
    [InlineData(24, false)]
    public async Task Le_portugues_e_ingles_com_posicoes_na_imagem_original(double size, bool dark)
    {
        var engine = new WindowsOcrEngine();
        Assert.SkipWhen(engine.InstalledLanguages.Count == 0, "Nenhum idioma de OCR neste PC.");
        var result = await engine.RecognizeAsync(Draw("Relatório de ação concluída\nThe quick brown dog runs", size, dark));
        Assert.Equal($"Relatório de ação concluída{Environment.NewLine}The quick brown dog runs", result.Text);
        var first = result.Lines[0].Words[0].Bounds;
        Assert.InRange(first.Left, 37, 45);
        Assert.InRange(first.Top, 28, 30 + size);
    }

    [Fact]
    public async Task Imagem_minima_ou_vazia_nao_falha()
    {
        var engine = new WindowsOcrEngine();
        Assert.SkipWhen(engine.InstalledLanguages.Count == 0, "Nenhum idioma de OCR neste PC.");
        Assert.Empty((await engine.RecognizeAsync(new PixelBuffer(1, 1))).Lines);
        Assert.Empty((await engine.RecognizeAsync(new PixelBuffer(300, 3))).Lines);
    }

    [Theory]
    [InlineData(400, 300, 2.5)]
    [InlineData(1920, 1080, 2.5)]
    [InlineData(3840, 2160, 1.389)]
    [InlineData(20000, 100, 0.4976)]
    public void Ampliacao_respeita_tempo_e_limite_do_motor(int width, int height, double expected) =>
        Assert.Equal(expected, WindowsOcrEngine.ScaleFor(width, height), 3);
}
