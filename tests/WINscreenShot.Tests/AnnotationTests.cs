using System.Collections.Immutable;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Imaging;
using WINscreenShot.Imaging.Redaction;

namespace WINscreenShot.Tests;

public class AnnotationTests
{
    internal static AnnotationEditor Editor() =>
        new(new Dictionary<ToolKind, ToolStyle>(), (text, size) => (text.Length * size, size * text.Split('\n').Length));

    private static void Drag(AnnotationEditor e, PointD from, PointD to, bool constrain = false)
    {
        Assert.True(e.PointerDown(from, 1, true, false));
        e.PointerMove(to, constrain);
        e.PointerUp();
    }

    private static AnnotationEditor With(ToolKind tool)
    {
        var e = Editor();
        e.SelectTool(tool);
        return e;
    }

    [Fact]
    public void Borracha_apaga_objetos_inteiros_e_desfaz_em_um_passo()
    {
        var e = With(ToolKind.Rectangle);
        Drag(e, new(10, 10), new(60, 60));
        e.SelectTool(ToolKind.Pen);
        Drag(e, new(100, 10), new(100, 90));
        e.SelectTool(ToolKind.Line);
        Drag(e, new(300, 10), new(300, 90));
        var all = e.Visible;

        e.SelectTool(ToolKind.ObjectEraser);
        Assert.Null(e.StyleKind);
        Drag(e, new(35, 35), new(36, 35)); // o meio de um retângulo vazio não encosta nele
        Assert.Equal(all, e.Visible);

        Drag(e, new(35, 35), new(200, 35)); // um movimento rápido ainda passa por tudo no caminho
        Assert.Equal(ToolKind.Line, Assert.Single(e.Visible).Kind);
        e.Undo();
        Assert.Equal(all, e.Visible);

        e.PointerDown(new(300, 50), 1, true, false);
        Assert.Equal(2, e.Visible.Count);
        Assert.True(e.Escape()); // Esc no meio do arrasto devolve o que foi tocado
        Assert.Equal(all, e.Visible);
        Assert.Equal(ToolKind.ObjectEraser, e.Tool);
    }

    [Theory]
    [InlineData(ToolKind.Bar)]
    [InlineData(ToolKind.Blur)]
    [InlineData(ToolKind.Mosaic)]
    [InlineData(ToolKind.Eraser)]
    public void Borracha_arrastada_tambem_apaga_ocultacoes(ToolKind kind)
    {
        var e = With(kind);
        Drag(e, new(100, 0), new(200, 100));
        e.SelectTool(ToolKind.Arrow);
        Drag(e, new(250, 50), new(350, 50));
        var all = e.Visible;
        e.SelectTool(ToolKind.ObjectEraser);
        Drag(e, new(20, 50), new(300, 50));
        Assert.Empty(e.Visible);
        e.Undo();
        Assert.Equal(all, e.Visible);
    }

    [Theory]
    [InlineData(ToolKind.Arrow)]
    [InlineData(ToolKind.Line)]
    [InlineData(ToolKind.Rectangle)]
    [InlineData(ToolKind.Ellipse)]
    [InlineData(ToolKind.Pen)]
    [InlineData(ToolKind.Highlighter)]
    [InlineData(ToolKind.Step)]
    public void Desenha_move_redimensiona_apaga_e_desfaz_tudo(ToolKind tool)
    {
        var e = With(tool);
        Drag(e, new(10, 10), new(110, 60));
        var created = Assert.Single(e.Visible);
        Assert.Equal(created.Id, e.SelectedId);

        e.SelectTool(null);
        var grab = tool switch { ToolKind.Rectangle => new PointD(10, 30), ToolKind.Ellipse => new(10, 35), ToolKind.Step => new(110, 60), ToolKind.Highlighter => new(50, 50) /* reto, em 45° */, _ => new(60, 35) };
        Drag(e, grab, grab.Offset(20, 5));
        var moved = Assert.Single(e.Visible);
        Assert.Equal(created.Bounds.Left + 20, moved.Bounds.Left, 6);
        Assert.Equal(created.Bounds.Top + 5, moved.Bounds.Top, 6);

        var corner = moved.Handles.Count == 2 ? 1 : moved.Handles.Count == 4 ? 2 : 4;
        Drag(e, moved.Handles[corner], moved.Handles[corner].Offset(15, 15));
        var resized = Assert.Single(e.Visible);
        Assert.True(resized.Bounds.Width > moved.Bounds.Width);

        e.DeleteSelected();
        Assert.Empty(e.Visible);
        e.Undo(); Assert.Equal(resized, Assert.Single(e.Visible));
        e.Undo(); Assert.Equal(moved, Assert.Single(e.Visible));
        e.Undo(); Assert.Equal(created, Assert.Single(e.Visible));
        e.Undo(); Assert.Empty(e.Visible);
        Assert.False(e.CanUndo);
        for (int i = 0; i < 4; i++) e.Redo();
        Assert.Empty(e.Visible);
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void Desfazer_e_ilimitado_e_nova_edicao_descarta_o_refazer()
    {
        var e = With(ToolKind.Line);
        for (int i = 0; i < 1000; i++) Drag(e, new(0, i * 40), new(50, i * 40));
        for (int i = 0; i < 1000; i++) e.Undo();
        Assert.Empty(e.Visible);
        e.Redo();
        Drag(e, new(500, 500), new(600, 500));
        Assert.False(e.CanRedo);
        Assert.Equal(2, e.Visible.Count);
    }

    [Fact]
    public void Clique_sem_arrastar_nao_cria_forma_vazia()
    {
        var e = With(ToolKind.Rectangle);
        Drag(e, new(10, 10), new(11, 10));
        Assert.Empty(e.Visible);
        Assert.False(e.CanUndo);
        Assert.Null(e.SelectedId);
    }

    [Fact]
    public void Clicar_sem_mover_nao_gera_passo_de_desfazer()
    {
        var e = With(ToolKind.Line);
        Drag(e, new(0, 0), new(100, 0));
        Drag(e, new(50, 0), new(50, 0));
        e.Undo();
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void Estilo_e_setas_consecutivos_viram_um_unico_passo()
    {
        var e = With(ToolKind.Line);
        Drag(e, new(0, 0), new(100, 0));
        for (int i = 5; i < 15; i++) e.SetStyle(e.CurrentStyle! with { Size = i });
        for (int i = 0; i < 10; i++) e.Nudge(1, 0);
        Assert.Equal(10, e.Visible[0].Bounds.Left);
        e.Undo();
        Assert.Equal((0, 14), (e.Visible[0].Bounds.Left, e.Visible[0].Style.Size));
        e.Undo();
        Assert.Equal(4, e.Visible[0].Style.Size);
    }

    [Fact]
    public void Cada_ferramenta_lembra_o_proprio_estilo()
    {
        var e = With(ToolKind.Rectangle);
        e.SetStyle(new(0x112233, 9, true));
        e.SelectTool(ToolKind.Pen);
        Assert.Equal(ToolStyle.DefaultFor(ToolKind.Pen), e.CurrentStyle);
        e.SelectTool(ToolKind.Rectangle);
        Assert.Equal(new ToolStyle(0x112233, 9, true), e.CurrentStyle);
        var next = new AnnotationEditor(e.Styles, (_, _) => (1, 1));
        next.SelectTool(ToolKind.Rectangle);
        Assert.Equal(new ToolStyle(0x112233, 9, true), next.CurrentStyle);
    }

    [Fact]
    public void Estilo_invalido_do_arquivo_e_corrigido()
    {
        var e = new AnnotationEditor(new Dictionary<ToolKind, ToolStyle> { [ToolKind.Pen] = new(-1, double.NaN, true) }, (_, _) => (1, 1));
        e.SelectTool(ToolKind.Pen);
        Assert.Equal(new ToolStyle(0xFFFFFF, 4), e.CurrentStyle);
    }

    [Fact]
    public void Apagar_um_passo_renumera_os_seguintes()
    {
        var e = With(ToolKind.Step);
        for (int i = 0; i < 3; i++) Drag(e, new(100 * i, 0), new(100 * i, 0));
        Assert.Equal(3, e.Visible.Count);
        Drag(e, new(100, 0), new(100, 0)); // seleciona o passo 2
        e.DeleteSelected();
        Assert.Equal([0, 200], e.Visible.Cast<StepAnnotation>().Select(s => s.Center.X)); // desenhados como 1 e 2
        e.Undo();
        Assert.Equal([0, 100, 200], e.Visible.Cast<StepAnnotation>().Select(s => s.Center.X));
    }

    [Fact]
    public void Texto_digita_reedita_e_some_se_ficar_vazio()
    {
        var e = With(ToolKind.Text);
        e.PointerDown(new(50, 50), 1, true, false);
        e.TypeText("abc");
        e.FinishText();
        var t = Assert.IsType<TextAnnotation>(Assert.Single(e.Visible));
        Assert.Equal((3 * 24 + 12, 24 + 12), (t.Width, t.Height));

        e.SelectTool(null);
        e.PointerDown(t.Bounds.Center, 1, true, isDoubleClick: true);
        Assert.Equal("abc", e.Text!.Text);
        Assert.Empty(e.Visible); // só a caixa de digitação aparece
        e.TypeText("abcd");
        e.FinishText();
        Assert.Equal(("abcd", t.Id), (((TextAnnotation)e.Visible[0]).Text, e.Visible[0].Id));

        e.PointerDown(t.Bounds.Center, 1, true, isDoubleClick: true);
        e.TypeText("  ");
        e.FinishText();
        Assert.Empty(e.Visible);
        e.Undo();
        Assert.Single(e.Visible);
    }

    [Fact]
    public void Clicar_fora_conclui_o_texto_sem_abrir_outro()
    {
        var e = With(ToolKind.Text);
        e.PointerDown(new(50, 50), 1, true, false);
        e.TypeText("oi");
        e.PointerDown(new(500, 500), 1, true, false);
        Assert.Null(e.Text);
        Assert.Single(e.Visible);
    }

    [Fact]
    public void Shift_faz_quadrado_e_linha_em_45_graus()
    {
        var e = With(ToolKind.Rectangle);
        Drag(e, new(0, 0), new(80, -30), constrain: true);
        Assert.Equal(new RectD(0, -80, 80, 0), e.Visible[0].Bounds);
        e = With(ToolKind.Line);
        Drag(e, new(0, 0), new(100, 8), constrain: true);
        Assert.Equal(0, ((LineAnnotation)e.Visible[0]).End.Y, 6);
    }

    [Fact]
    public void Marca_texto_e_reto_e_shift_deixa_livre()
    {
        static StrokeAnnotation Draw(ToolKind tool, bool shift, bool releaseEarly = false)
        {
            var e = With(tool);
            e.PointerDown(new(0, 0), 1, true, false);
            foreach (var p in new PointD[] { new(30, 20), new(60, -15), new(100, 6) }) e.PointerMove(p, shift);
            if (releaseEarly) e.PointerMove(new(103, 8), false);
            e.PointerUp();
            return (StrokeAnnotation)e.Visible[0];
        }
        var straight = Draw(ToolKind.Highlighter, shift: false);
        Assert.Equal(2, straight.Points.Count);
        Assert.Equal(0, straight.Points[1].Y, 6);
        Assert.Equal(4, Draw(ToolKind.Highlighter, shift: true).Points.Count);
        Assert.Equal(5, Draw(ToolKind.Highlighter, shift: true, releaseEarly: true).Points.Count);
        Assert.Equal(4, Draw(ToolKind.Pen, shift: false).Points.Count);
        Assert.Equal(2, Draw(ToolKind.Pen, shift: true).Points.Count);
    }

    [Fact]
    public void Redimensionar_traco_atravessando_o_lado_oposto_espelha()
    {
        var s = new StrokeAnnotation(Guid.NewGuid(), ToolKind.Pen, new(0, 2), 1, [new(0, 0), new(10, 5), new(20, 10)]);
        var r = s.Resize(3, new(-20, 5), false);
        Assert.Equal(new RectD(-20, 0, 0, 10), r.Bounds);
        Assert.Equal(new PointD(-10, 5), ((StrokeAnnotation)r).Points[1]);
    }

    [Fact]
    public void Barra_nunca_sai_da_tela()
    {
        const double w = 560, h = 86;
        foreach (var (sw, sh) in new[] { (1920.0, 1080.0), (1024.0, 600.0), (1066.7, 1706.7) })
            for (double x = 0; x < sw; x += 61)
                for (double y = 0; y < sh; y += 47)
                    foreach (double size in new[] { 1.0, 90, 400, 3000 })
                    {
                        var sel = new DipRect(x, y, Math.Min(size, sw - x), Math.Min(size, sh - y));
                        var p = ToolbarPlacement.Place(sel, sw, sh, w, h);
                        Assert.True(p.X >= 0 && p.Y >= 0 && p.X + w <= sw && p.Y + h <= sh, $"{sel} em {sw}x{sh}: {p}");
                    }
    }

    [Fact]
    public void Barra_fica_abaixo_depois_acima_depois_dentro()
    {
        Assert.Equal(new ToolbarPosition(700, 510, false), ToolbarPlacement.Place(new(600, 300, 600, 200), 1920, 1080, 500, 90));
        Assert.True(ToolbarPlacement.Place(new(600, 700, 600, 370), 1920, 1080, 500, 90) is { OptionsFirst: true, Y: 572 });
        Assert.True(ToolbarPlacement.Place(new(0, 0, 1920, 1080), 1920, 1080, 500, 90) is { OptionsFirst: true, Y: 980 });
    }

    private static readonly PixelRect Area = new(-100, 50, 200, 120);

    /// <summary>O WPF exige uma thread STA para compor.</summary>
    private static PixelBuffer Compose(params Annotation[] items)
    {
        var image = new PixelBuffer(Area.Width, Area.Height);
        for (int i = 0; i < image.Data.Length; i += 4)
            (image.Data[i], image.Data[i + 1], image.Data[i + 2], image.Data[i + 3]) = ((byte)(i * 7), (byte)(i / 800), 77, 255);
        PixelBuffer? result = null;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = AnnotationRenderer.Compose(image, Area, items, new RedactionLayer(RedactionTests.Screen(image, Area))); }
            catch (Exception e) { error = e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        return result!;
    }

    [Fact]
    public void Exportacao_achata_a_anotacao_no_lugar_certo_e_preserva_o_resto()
    {
        var original = Compose();
        var box = new BoxAnnotation(Guid.NewGuid(), ToolKind.Rectangle, new(0x112233, 2, true), 1, new(-60, 70, -20, 100));
        var c = Compose(box);
        Assert.Equal(new PixelColor(0x11, 0x22, 0x33), c[60, 35]);
        for (int y = 0; y < c.Height; y++)
            for (int x = 0; x < c.Width; x++)
                if (x is < 38 or > 82 || y is < 18 or > 52) Assert.Equal(original[x, y], c[x, y]);
        Assert.All(Enumerable.Range(0, c.Width * c.Height), i => Assert.Equal(255, c.Data[i * 4 + 3]));
    }

    [Fact]
    public void Todas_as_ferramentas_deixam_marca_na_exportacao()
    {
        var original = Compose();
        var style = new ToolStyle(0x00FF00, 12);
        Annotation[] all =
        [
            new LineAnnotation(Guid.NewGuid(), ToolKind.Arrow, style, 1.5, new(-90, 60), new(80, 150)),
            new LineAnnotation(Guid.NewGuid(), ToolKind.Line, style, 1, new(-90, 60), new(80, 150)),
            new BoxAnnotation(Guid.NewGuid(), ToolKind.Ellipse, style, 1, new(-60, 70, 40, 140)),
            new StrokeAnnotation(Guid.NewGuid(), ToolKind.Pen, style, 1, ImmutableList.Create<PointD>(new(-80, 80), new(0, 90), new(50, 140))),
            new StrokeAnnotation(Guid.NewGuid(), ToolKind.Highlighter, style, 1, ImmutableList.Create<PointD>(new(-80, 80), new(50, 80))),
            new TextAnnotation(Guid.NewGuid(), new(0x00FF00, 40), 1, new(-80, 70), "Ação", 0, 0),
            new StepAnnotation(Guid.NewGuid(), new(0x00FF00, 40), 1, new(0, 110)),
        ];
        foreach (var a in all)
            Assert.True(Compose(a).Data.Zip(original.Data).Count(p => p.First != p.Second) > 300, a.Kind.ToString());
    }

    [Fact]
    public void Marca_texto_nao_escurece_ao_cruzar_o_proprio_traco()
    {
        var s = new StrokeAnnotation(Guid.NewGuid(), ToolKind.Highlighter, new(0xFFFF00, 20), 1,
            ImmutableList.Create<PointD>(new(-80, 100), new(80, 100), new(80, 101), new(-80, 101)));
        var original = Compose();
        var c = Compose(s);
        Assert.InRange(c[100, 50].R, original[100, 50].R + 1, 77 + (255 - 77) * 0.45);
    }
}
