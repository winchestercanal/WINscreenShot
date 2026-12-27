using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;

namespace WINscreenShot.Tests;

public class SensitiveReviewTests
{
    private static readonly RectD Mail = new(100, 100, 200, 120), Phone = new(100, 140, 200, 160), Other = new(300, 100, 380, 120);
    private static readonly OcrResult Text = new([new([new("a@b.com", Mail), new("palavra", Other)]), new([new("1234", Phone)])]);

    private static Detection Found(SensitiveKind kind, RectD box) => new(kind, box, 0, 0, 1);

    private static (AnnotationEditor, SensitiveReview) New(params SensitiveKind[] disabled)
    {
        var e = AnnotationTests.Editor();
        return (e, new(e, ToolKind.Bar, disabled.ToHashSet()));
    }

    private static void Scan(SensitiveReview r, string step, params Detection[] found) => r.Add(Text, found, _ => 1, step);

    [Fact]
    public void As_duas_leituras_viram_um_passo_do_desfazer_sem_duplicar()
    {
        var (e, r) = New();
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        Scan(r, "1", Found(SensitiveKind.Email, new(98, 100, 230, 121)), Found(SensitiveKind.Phone, Phone));
        Assert.Equal(2, r.Hidden.Count());
        var mail = r.Hidden.First(a => a.Source == SensitiveKind.Email);
        Assert.True(mail.Bounds.Left <= 98 && mail.Bounds.Right >= 230);
        Assert.All(r.Hidden, a => Assert.Equal(ToolKind.Bar, a.Kind));
        e.Undo();
        Assert.Empty(r.Hidden);
        e.Redo();
        Assert.Equal(2, r.Hidden.Count());
    }

    [Fact]
    public void Categoria_desliga_e_volta_com_a_contagem()
    {
        var (_, r) = New();
        Scan(r, "1", Found(SensitiveKind.Email, Mail), Found(SensitiveKind.Phone, Phone));
        r.Toggle(SensitiveKind.Email);
        Assert.Equal([new(SensitiveKind.Email, 1, false), new(SensitiveKind.Phone, 1, true)], r.Categories);
        Scan(r, "1", Found(SensitiveKind.Email, Mail), Found(SensitiveKind.Email, Other)); // segunda leitura respeita a escolha
        Assert.Equal(new(SensitiveKind.Email, 2, false), r.Categories[0]);
        r.SetEffect(ToolKind.Mosaic);
        r.Toggle(SensitiveKind.Email);
        Assert.Equal(3, r.Hidden.Count());
        Assert.All(r.Hidden, a => Assert.Equal(ToolKind.Mosaic, a.Kind));
    }

    [Fact]
    public void Desfazer_a_troca_de_estilo_volta_o_estilo_em_uso()
    {
        var (e, r) = New();
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        r.SetEffect(ToolKind.Blur);
        Assert.Equal(ToolKind.Blur, r.Effect);
        e.Undo();
        Assert.Equal(ToolKind.Bar, r.Effect);
        e.Redo();
        r.Toggle(SensitiveKind.Email); // sem nada oculto, o estilo escolhido continua valendo
        Assert.Equal(ToolKind.Blur, r.Effect);
    }

    [Fact]
    public void Cor_da_tarja_vale_para_as_atuais_e_as_proximas_e_desfaz()
    {
        var (e, r) = New();
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        r.SetBarColor(0x123456);
        r.AddArea(Other, 1);
        Assert.All(r.Hidden, a => Assert.Equal(0x123456, a.Style.Color));
        Assert.Equal(0x123456, e.Styles[ToolKind.Bar].Color);
        e.Undo();
        e.Undo();
        Assert.Equal(0, r.BarColor);
    }

    [Fact]
    public void Linhas_vizinhas_nao_viram_uma_area_so()
    {
        var (_, r) = New();
        Scan(r, "1", Found(SensitiveKind.Phone, new(100, 100, 200, 124)), Found(SensitiveKind.Phone, new(100, 114, 200, 138)));
        Assert.Equal(2, r.Hidden.Count());
    }

    [Fact]
    public void Categoria_desativada_aparece_no_painel_mas_nao_oculta()
    {
        var (_, r) = New(SensitiveKind.Phone);
        Scan(r, "1", Found(SensitiveKind.Phone, Phone));
        Assert.Empty(r.Hidden);
        Assert.Equal([new(SensitiveKind.Phone, 1, false)], r.Categories);
    }

    [Fact]
    public void Removido_com_X_nao_volta_na_segunda_leitura()
    {
        var (e, r) = New();
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        r.Remove(r.Hidden.Single().Id);
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        Assert.Empty(r.Hidden);
        e.Undo();
        Assert.Single(r.Hidden);
    }

    [Fact]
    public void Nova_busca_descarta_deteccoes_e_mantem_o_que_o_usuario_fez()
    {
        var (e, r) = New();
        e.SelectTool(ToolKind.Rectangle);
        e.PointerDown(new(10, 10), 1, true, false);
        e.PointerMove(new(50, 50), false);
        e.PointerUp();
        Scan(r, "1", Found(SensitiveKind.Email, Mail));
        r.AddWordAt(Other.Center, 1);
        r.AddWordAt(Other.Center, 1); // já oculta
        Assert.Equal(3, e.Visible.Count());
        r.Restart();
        Assert.Equal([null, SensitiveKind.Manual], e.Visible.Select(a => a.Source));
    }

    private static (OverlaySession, Func<int>) Session()
    {
        var s = TextModeTests.Session();
        int scans = 0;
        s.ScanNeeded += () =>
        {
            scans++;
            s.Review.Add(Text, [Found(SensitiveKind.Email, Mail)], _ => 1, $"{scans}");
            s.EndScan();
        };
        s.ToggleReviewMode();
        return (s, () => scans);
    }

    private static void Drag(OverlaySession s, PixelPoint from, PixelPoint to)
    {
        s.PointerDown(from);
        s.PointerMove(to);
        s.PointerUp(to);
    }

    [Fact]
    public void Revisao_remove_no_X_oculta_palavra_no_clique_e_area_no_arrasto()
    {
        var (s, _) = Session();
        var area = s.Selection;
        var box = s.Review.Hidden.Single().Bounds;
        var x = new PixelPoint((int)box.Right, (int)box.Top);
        s.PointerMove(x);
        Assert.Equal(CursorShape.Hand, s.CursorShape);
        Drag(s, x, x);
        Assert.Empty(s.Review.Hidden);
        Drag(s, new(340, 110), new(340, 110));
        Assert.Equal(SensitiveKind.Manual, s.Review.Hidden.Single().Source);
        Drag(s, new(400, 300), new(900, 400)); // o excesso fora da área é cortado
        Assert.Equal((400, s.Selection!.Value.Right), ((int)s.Review.Hidden.Last().Bounds.Left, (int)s.Review.Hidden.Last().Bounds.Right));
        Assert.Equal(area, s.Selection);
        Assert.Null(s.Review.Draft);
    }

    [Fact]
    public void Sair_da_revisao_mantem_oculto_e_voltar_nao_busca_de_novo()
    {
        var (s, scans) = Session();
        Assert.True(s.Escape());
        Assert.False(s.ReviewMode);
        Assert.Single(s.Review.Hidden);
        s.ToggleReviewMode();
        Assert.Equal(1, scans());
        s.Edit(a => a.SelectTool(ToolKind.Blur));
        Assert.False(s.ReviewMode);
        s.NudgeSize(-5, 0); // área nova é analisada mesmo fora da revisão
        Assert.Equal(2, scans());
        Assert.Single(s.Review.Hidden);
    }
}
