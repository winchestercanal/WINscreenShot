using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;

namespace WINscreenShot.Tests;

public class SelectionTests
{
    private static readonly PixelRect Bounds = PixelRect.FromEdges(-500, -300, 1000, 800);

    private static SelectionEditor With(PixelRect r)
    {
        var e = new SelectionEditor(Bounds);
        e.Set(r);
        return e;
    }

    [Fact]
    public void Arrasto_para_tras_inclui_os_dois_pixels()
    {
        var e = new SelectionEditor(Bounds);
        e.BeginCreate(new(10, 10));
        e.Update(new(-20, -5));
        e.End();
        Assert.Equal(PixelRect.FromEdges(-20, -5, 11, 11), e.Selection);
    }

    [Fact]
    public void Arrasto_alcanca_o_ultimo_pixel_e_nao_passa_dele()
    {
        var e = new SelectionEditor(Bounds);
        e.BeginCreate(new(-500, -300));
        e.Update(new(5000, 5000));
        Assert.Equal(Bounds, e.Selection);
    }

    [Theory]
    [InlineData(100, 100, SelectionHandle.Left | SelectionHandle.Top)]
    [InlineData(299, 199, SelectionHandle.Right | SelectionHandle.Bottom)]
    [InlineData(200, 98, SelectionHandle.Top)]
    [InlineData(303, 150, SelectionHandle.Right)]
    [InlineData(200, 150, SelectionHandle.Move)]
    [InlineData(400, 150, SelectionHandle.None)]
    public void Identifica_a_alca(int x, int y, SelectionHandle expected) =>
        Assert.Equal(expected, With(new(100, 100, 200, 100)).HitTest(new(x, y), 6));

    [Fact]
    public void Selecao_pequena_ainda_pode_ser_movida() =>
        Assert.Equal(SelectionHandle.Move, With(new(0, 0, 8, 8)).HitTest(new(4, 4), 7));

    [Fact]
    public void Redimensionar_pode_inverter_os_lados()
    {
        var e = With(new(100, 100, 50, 50));
        e.BeginEdit(SelectionHandle.Right, new(150, 120));
        e.Update(new(80, 120));
        Assert.Equal(PixelRect.FromEdges(80, 100, 101, 150), e.Selection);
    }

    [Fact]
    public void Clicar_na_alca_sem_mover_nao_altera()
    {
        var e = With(new(100, 100, 50, 50));
        e.BeginEdit(SelectionHandle.Right, new(153, 120));
        e.Update(new(153, 120));
        Assert.Equal(new PixelRect(100, 100, 50, 50), e.Selection);
    }

    [Fact]
    public void Mover_para_na_borda_sem_encolher()
    {
        var e = With(new(100, 100, 50, 50));
        e.BeginEdit(SelectionHandle.Move, new(120, 120));
        e.Update(new(-9999, 9999));
        Assert.Equal(new PixelRect(-500, 750, 50, 50), e.Selection);
    }

    [Fact]
    public void Setas_movem_e_redimensionam_dentro_dos_limites()
    {
        var e = With(new(998, 0, 2, 1));
        e.Nudge(1, -1);
        Assert.Equal(new PixelRect(998, -1, 2, 1), e.Selection);
        e.NudgeSize(-5, 3);
        Assert.Equal(new PixelRect(998, -1, 1, 4), e.Selection);
    }

    [Fact]
    public void Cancelar_restaura_a_selecao_anterior()
    {
        var e = With(new(1, 2, 30, 40));
        e.BeginCreate(new(300, 300));
        e.Update(new(400, 400));
        e.CancelEdit();
        Assert.Equal(new PixelRect(1, 2, 30, 40), e.Selection);
    }

    private static OverlaySession Session(params PixelRect[] windows) => Session(windows, ClickAction.CopyColor);

    private static OverlaySession Session(PixelRect[] windows, ClickAction left)
    {
        MonitorFrame Frame(PixelRect r, double scale) => new(new(1, "m", r, scale, false), new PixelBuffer(r.Width, r.Height));
        return new(new FrozenScreen([Frame(new(0, 0, 400, 300), 1), Frame(new(-300, 0, 300, 300), 1.5)]), windows, new(5, 5), AnnotationTests.Editor()) { LeftClick = left };
    }

    [Fact]
    public void Botao_direito_captura_a_janela_da_frente_recortada_na_tela()
    {
        var s = Session(new PixelRect(350, 50, 200, 100), new PixelRect(300, 0, 100, 300));
        s.PointerMove(new(360, 60));
        s.ColorPicked += _ => Assert.Fail("não deveria copiar");
        s.RightClick(new(361, 61));
        Assert.Equal(new PixelRect(350, 50, 50, 100), s.Selection);
    }

    [Fact]
    public void Botao_direito_sem_janela_captura_o_monitor()
    {
        var s = Session();
        s.RightClick(new(-10, 10));
        Assert.Equal(new PixelRect(-300, 0, 300, 300), s.Selection);
    }

    [Fact]
    public void Botao_direito_nao_mexe_em_uma_selecao_pronta()
    {
        var s = Session(new PixelRect(0, 0, 100, 100));
        s.PointerDown(new(150, 150));
        s.PointerUp(new(250, 250));
        s.RightClick(new(20, 20));
        Assert.Equal(new PixelRect(150, 150, 101, 101), s.Selection);
    }

    [Fact]
    public void Cliques_invertidos_trocam_as_acoes()
    {
        var s = Session([new PixelRect(0, 0, 100, 100)], ClickAction.CaptureWindow);
        int colors = 0;
        s.ColorPicked += _ => colors++;
        s.RightClick(new(20, 20));
        Assert.Equal(1, colors);
        Assert.Null(s.Selection);
        s.PointerDown(new(20, 20));
        s.PointerUp(new(20, 20));
        Assert.Equal(1, colors);
        Assert.Equal(new PixelRect(0, 0, 100, 100), s.Selection);
    }

    [Fact]
    public void Painel_de_cores_abre_no_pixel_e_clicar_fora_so_fecha()
    {
        var s = Session(new PixelRect(0, 0, 100, 100));
        s.ColorPicked += _ => Assert.Fail("não deveria copiar");
        s.OpenPalette(new(30, 20));
        Assert.Equal(s.Screen.ColorAt(new(30, 20)), s.Palette);
        Assert.False(s.ShowMagnifier);
        s.PointerMove(new(200, 200));
        Assert.Equal(new PixelPoint(30, 20), s.Cursor);
        s.PointerDown(new(200, 200));
        s.PointerUp(new(200, 200));
        Assert.Null(s.Palette);
        Assert.Null(s.Selection);

        s.OpenPalette(new(30, 20));
        Assert.True(s.Escape());
        Assert.Null(s.Palette);
        Assert.False(s.Escape());
    }

    private static OverlaySession Selected()
    {
        var s = Session();
        s.PointerDown(new(50, 50));
        s.PointerUp(new(250, 250));
        var data = s.Screen.Frames[0].Pixels.Data;
        Array.Clear(data);
        (data[(80 * 400 + 90) * 4 + 2], data[(80 * 400 + 90) * 4 + 1]) = (0x12, 0xAB);
        return s;
    }

    [Fact]
    public void Conta_gotas_por_clique_espera_o_pixel_e_nao_desenha()
    {
        var s = Selected();
        s.Edit(a => a.SelectTool(ToolKind.Arrow));
        PixelColor? picked = null;
        s.BeginSampling(c => picked = c, new(200, 280));
        s.PointerUp(new(201, 280)); // soltou no próprio botão
        Assert.True(s.Sampling);
        Assert.True(s.ShowMagnifier);
        Assert.False(s.ShowToolbar);
        s.PointerDown(new(60, 60));
        s.PointerMove(new(90, 80)); // dá para ajustar antes de soltar
        s.PointerUp(new(90, 80));
        Assert.Equal("#12AB00", picked.ToString());
        Assert.False(s.Sampling);
        Assert.True(s.ShowToolbar);
        Assert.Empty(s.Annotations.Visible);
        Assert.Equal(ToolKind.Arrow, s.Annotations.Tool);
    }

    [Fact]
    public void Conta_gotas_arrastado_escolhe_ao_soltar_e_ve_as_anotacoes()
    {
        var s = Selected();
        PixelColor? picked = null;
        s.BeginSampling(c => picked = c, new(200, 280));
        s.PointerMove(new(150, 200));
        s.PointerUp(new(90, 80));
        Assert.Equal("#12AB00", picked.ToString());

        s.Edit(a => a.SelectTool(ToolKind.Step));
        s.PointerDown(new(100, 100));
        s.PointerUp(new(100, 100));
        s.Flatten = area => { var b = new PixelBuffer(area.Width, area.Height); b.Data.AsSpan().Fill(0x40); return b; };
        s.BeginSampling(c => picked = c, new(200, 280));
        s.PointerUp(new(90, 80));
        Assert.Equal("#404040", picked.ToString());
        s.BeginSampling(c => picked = c, new(200, 280));
        s.PointerUp(new(10, 10)); // fora da seleção vale a tela
        Assert.Equal("#000000", picked.ToString());
    }

    [Fact]
    public void Esc_e_botao_direito_cancelam_o_conta_gotas_sem_fechar()
    {
        var s = Selected();
        s.BeginSampling(_ => Assert.Fail("não deveria escolher"));
        Assert.True(s.Escape());
        Assert.False(s.Sampling);
        s.BeginSampling(_ => Assert.Fail("não deveria escolher"));
        s.RightClick(new(90, 80));
        Assert.False(s.Sampling);
        Assert.NotNull(s.Selection);
    }

    [Fact]
    public void Clique_simples_copia_a_cor_e_nao_cria_selecao()
    {
        var s = Session(new PixelRect(0, 0, 100, 100));
        (s.Screen.Frames[0].Pixels.Data[(20 * 400 + 30) * 4 + 2], s.Screen.Frames[0].Pixels.Data[(20 * 400 + 30) * 4 + 1], s.Screen.Frames[0].Pixels.Data[(20 * 400 + 30) * 4]) = (0x12, 0xAB, 0xEF);
        PixelColor? picked = null;
        s.ColorPicked += c => picked = c;
        s.PointerDown(new(30, 20));
        s.PointerUp(new(30, 20));
        Assert.Equal("#12ABEF", picked.ToString());
        Assert.Null(s.Selection);
    }

    [Fact]
    public void Arrasto_e_clique_fora_da_selecao_nao_copiam_cor()
    {
        var s = Session();
        s.ColorPicked += _ => Assert.Fail("não deveria copiar");
        s.PointerDown(new(50, 50));
        s.PointerUp(new(150, 150));
        s.PointerDown(new(300, 250));
        s.PointerUp(new(300, 250));
        Assert.Equal(new PixelRect(50, 50, 101, 101), s.Selection);
    }

    [Fact]
    public void Desenha_dentro_da_selecao_e_esc_sai_em_etapas()
    {
        var s = Session();
        s.PointerDown(new(50, 50));
        s.PointerUp(new(250, 250));
        s.Edit(a => a.SelectTool(ToolKind.Rectangle));
        s.PointerDown(new(100, 100));
        s.PointerUp(new(160, 150));
        Assert.Single(s.Annotations.Visible);
        Assert.Equal(new PixelRect(50, 50, 201, 201), s.Selection);
        Assert.True(s.Escape()); // ferramenta
        Assert.Null(s.Annotations.Tool);
        Assert.False(s.Escape()); // agora fecha
    }

    [Fact]
    public void Com_ferramenta_ativa_as_alcas_da_selecao_ainda_funcionam()
    {
        var s = Session();
        s.PointerDown(new(50, 50));
        s.PointerUp(new(250, 250));
        s.Edit(a => a.SelectTool(ToolKind.Pen));
        s.PointerDown(new(250, 250));
        s.PointerUp(new(280, 270));
        Assert.Equal(PixelRect.FromEdges(50, 50, 281, 271), s.Selection);
        Assert.Empty(s.Annotations.Visible);
        s.PointerDown(new(51, 120)); // junto à borda, longe das alças: desenha
        s.PointerUp(new(90, 120));
        Assert.Single(s.Annotations.Visible);
    }

    [Fact]
    public void Arrasto_atravessa_monitores_e_esconde_o_destaque()
    {
        var s = Session();
        Assert.NotNull(s.Hover);
        s.PointerDown(new(-50, 20));
        s.PointerMove(new(60, 90));
        Assert.True(s.ShowMagnifier);
        s.PointerUp(new(60, 90));
        Assert.Equal(PixelRect.FromEdges(-50, 20, 61, 91), s.Selection);
        Assert.Null(s.Hover);
        Assert.False(s.ShowMagnifier);
    }

    [Fact]
    public void Esc_cancela_o_arrasto_antes_de_fechar()
    {
        var s = Session();
        s.PointerDown(new(10, 10));
        s.PointerMove(new(100, 100));
        Assert.True(s.CancelPointer());
        Assert.Null(s.Selection);
        Assert.False(s.CancelPointer());
    }
}
