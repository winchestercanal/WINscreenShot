using WINscreenShot.App.Palette;
using WINscreenShot.App.Settings;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.Tests;

public class ColorTests
{
    private static PixelColor Rgb(int v) => new((byte)(v >> 16), (byte)(v >> 8), (byte)v);

    [Theory]
    [InlineData(0x1E90FF, ColorFormat.Hex, "#1E90FF")]
    [InlineData(0x1E90FF, ColorFormat.Rgb, "rgb(30, 144, 255)")]
    [InlineData(0x1E90FF, ColorFormat.Hsl, "hsl(210, 100%, 56%)")]
    [InlineData(0x1E90FF, ColorFormat.Hsv, "hsv(210, 88%, 100%)")]
    [InlineData(0x1E90FF, ColorFormat.Cmyk, "cmyk(88%, 44%, 0%, 0%)")]
    [InlineData(0x1E90FF, ColorFormat.Web, "dodgerblue")]
    [InlineData(0x000000, ColorFormat.Cmyk, "cmyk(0%, 0%, 0%, 100%)")]
    [InlineData(0x000000, ColorFormat.Hsl, "hsl(0, 0%, 0%)")]
    [InlineData(0xFF0001, ColorFormat.Hsl, "hsl(0, 100%, 50%)")]
    [InlineData(0x000000, ColorFormat.Hcl, "lch(0% 0 0)")]
    [InlineData(0xFFFFFF, ColorFormat.Hcl, "lch(100% 0 0)")]
    [InlineData(0xFF0000, ColorFormat.Hcl, "lch(54.3% 106.8 40.9)")]
    [InlineData(0x0000FF, ColorFormat.Hcl, "lch(29.6% 131.2 301.4)")]
    [InlineData(0x00FFFF, ColorFormat.Web, "cyan")]
    [InlineData(0x663399, ColorFormat.Web, "rebeccapurple")]
    public void Escreve_cada_formato(int color, ColorFormat format, string expected) => Assert.Equal(expected, ColorText.Format(Rgb(color), format));

    [Theory]
    [InlineData(0x0000FF, "azul")]
    [InlineData(0x050505, "preto")]
    [InlineData(0x00FFFF, "ciano")]
    [InlineData(0xFFC0CB, "rosa")]
    [InlineData(0xFE0505, "vermelho")]
    [InlineData(0x1A6FE0, "azul-royal")]
    [InlineData(0x1080D0, "azul")]
    [InlineData(0xFDFDFD, "branco")]
    [InlineData(0x7A7A7A, "cinza")]
    [InlineData(0x202020, "cinza-escuro")]
    [InlineData(0x0D0D60, "azul-marinho")]
    [InlineData(0x22AA33, "verde")]
    [InlineData(0xFF7A10, "laranja")]
    [InlineData(0xF5E010, "amarelo")]
    [InlineData(0x8B4513, "marrom")]
    public void Da_o_nome_comum_mais_proximo(int color, string expected) => Assert.Equal(expected, ColorText.Format(Rgb(color), ColorFormat.Name));

    [Fact]
    public void Avisa_quando_a_cor_com_nome_e_so_a_mais_proxima()
    {
        Assert.True(ColorText.IsExact(Rgb(0x1E90FF), ColorFormat.Web));
        Assert.False(ColorText.IsExact(Rgb(0x1E91FF), ColorFormat.Web));
        Assert.False(ColorText.IsExact(Rgb(0x1A6FE0), ColorFormat.Name));
        Assert.True(ColorText.IsExact(Rgb(0x1E91FF), ColorFormat.Rgb));
    }

    [Fact]
    public void Historico_guarda_sem_repetir_e_sobrevive_a_arquivo_ruim()
    {
        string folder = Directory.CreateTempSubdirectory("cores").FullName;
        try
        {
            var h = new ColorHistory(folder);
            for (int i = 0; i < 30; i++) h.Add(Rgb(i));
            h.Add(Rgb(20));
            Assert.Equal(ColorHistory.Capacity, h.Items.Count);
            Assert.Equal([Rgb(20), Rgb(29)], h.Items.Take(2));
            Assert.Single(h.Items, Rgb(20));
            Assert.Equal(h.Items, new ColorHistory(folder).Items);

            h.Clear();
            Assert.Empty(new ColorHistory(folder).Items);
            File.WriteAllText(Path.Combine(folder, "cores.json"), "{ruim");
            Assert.Empty(new ColorHistory(folder).Items);
            File.WriteAllText(Path.Combine(folder, "cores.json"), """["#010203", "x", null]""");
            Assert.Equal([Rgb(0x010203)], new ColorHistory(folder).Items);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Painel_copia_a_cor_escolhida_no_formato_escolhido()
    {
        string folder = Directory.CreateTempSubdirectory("cores").FullName;
        try
        {
            var history = new ColorHistory(folder);
            history.Add(Rgb(0x1E90FF));
            var frame = new MonitorFrame(new(1, "m", new(0, 0, 50, 50), 1, false), new PixelBuffer(50, 50));
            Array.Clear(frame.Pixels.Data);
            var session = new OverlaySession(new FrozenScreen([frame]), [], new(5, 5), AnnotationTests.Editor()) { ColorFormat = ColorFormat.Rgb };
            (PixelColor, ColorFormat)? copied = null;
            var vm = new ColorPanelViewModel(session, history, (c, f) => copied = (c, f));
            session.Changed += vm.Refresh;
            session.OpenPalette(new(10, 10));

            Assert.True(vm.Current!.IsSelected);
            vm.CopyDefault();
            Assert.Equal((Rgb(0), ColorFormat.Rgb), copied);
            vm.SelectCommand.Execute(vm.Recent[0]);
            Assert.False(vm.Current.IsSelected);
            vm.CopyCommand.Execute(vm.Formats.Single(f => f.Value == "dodgerblue"));
            Assert.Equal((Rgb(0x1E90FF), ColorFormat.Web), copied);
            Assert.Equal(ColorFormat.Rgb, vm.Formats.Single(f => f.IsDefault).Format);
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Pagina_de_cores_so_apaga_o_historico_ao_salvar()
    {
        int cleared = 0;
        var page = new ColorsPage(new(), true, () => cleared++) { LeftClick = ClickAction.CaptureWindow, Format = ColorFormat.Hsl };
        page.Commit();
        Assert.Equal(0, cleared);
        page.ClearCommand.Execute(null);
        Assert.Equal(0, cleared);
        Assert.False(page.ClearCommand.CanExecute(null));
        page.Commit();
        Assert.Equal(1, cleared);
        var s = page.Apply(new AppSettings());
        Assert.Equal((ClickAction.CaptureWindow, ColorFormat.Hsl), (s.LeftClick, s.ColorFormat));
        Assert.False(new ColorsPage(new(), false, () => { }).ClearCommand.CanExecute(null));
    }
}
