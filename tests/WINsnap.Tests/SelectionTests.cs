using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Overlay;

namespace WINsnap.Tests;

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

    private static OverlaySession Session(params PixelRect[] windows)
    {
        MonitorFrame Frame(PixelRect r, double scale) => new(new(1, "m", r, scale, false), new PixelBuffer(r.Width, r.Height));
        return new(new FrozenScreen([Frame(new(0, 0, 400, 300), 1), Frame(new(-300, 0, 300, 300), 1.5)]), windows, new(5, 5));
    }

    [Fact]
    public void Clique_captura_a_janela_da_frente_recortada_na_tela()
    {
        var s = Session(new PixelRect(350, 50, 200, 100), new PixelRect(300, 0, 100, 300));
        s.PointerMove(new(360, 60));
        s.PointerDown(new(360, 60));
        s.PointerUp(new(361, 61));
        Assert.Equal(new PixelRect(350, 50, 50, 100), s.Selection);
    }

    [Fact]
    public void Clique_sem_janela_captura_o_monitor()
    {
        var s = Session();
        s.PointerDown(new(-10, 10));
        s.PointerUp(new(-10, 10));
        Assert.Equal(new PixelRect(-300, 0, 300, 300), s.Selection);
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
