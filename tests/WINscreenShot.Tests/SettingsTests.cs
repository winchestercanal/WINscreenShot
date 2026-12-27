using System.Reflection;
using WINscreenShot.App.Hotkey;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.Tests;

public class SettingsTests
{
    [Theory]
    [InlineData("Ctrl+Shift+S", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 'S')]
    [InlineData("printscreen", HotkeyModifiers.None, 0x2C)]
    [InlineData("Alt + F4", HotkeyModifiers.Alt, 0x73)]
    [InlineData("Ctrl+1", HotkeyModifiers.Ctrl, '1')]
    public void Le_atalhos(string text, HotkeyModifiers m, int key)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var g));
        Assert.Equal(new HotkeyGesture(m, key), g);
        Assert.True(HotkeyGesture.TryParse(g.ToString(), out var again));
        Assert.Equal(g, again);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("S")]
    [InlineData("Shift+S")]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Banana")]
    public void Recusa_atalhos_invalidos(string? text) => Assert.False(HotkeyGesture.TryParse(text, out _));

    [Fact]
    public void Nome_de_arquivo_expande_data_e_limpa_caracteres()
    {
        var now = new DateTime(2026, 12, 26, 9, 5, 7);
        Assert.Equal("Tela 2026-12-26_09-05-07", FileNaming.Expand("Tela {yyyy-MM-dd}_{HH-mm-ss}", now));
        Assert.Equal("a-b-c", FileNaming.Expand("a/b:c", now));
        Assert.Equal("WINscreenShot", FileNaming.Expand("  ", now));
    }

    [Fact]
    public void Pasta_com_barras_normais_e_aceita() =>
        Assert.Equal(@"D:\a\b", new AppSettings { SaveFolder = "D:/a/b" }.EffectiveSaveFolder);

    [Fact]
    public void Nunca_sobrescreve()
    {
        var used = new HashSet<string> { @"C:\x\a.png", @"C:\x\a (2).png" };
        Assert.Equal(@"C:\x\a (3).png", FileNaming.UniquePath(@"C:\x", "a", ".png", used.Contains));
    }

    [Fact]
    public void Configuracoes_salvam_e_arquivo_corrompido_volta_ao_padrao()
    {
        var folder = Directory.CreateTempSubdirectory("winscreenshot-test").FullName;
        try
        {
            new SettingsStore(folder).Save(new AppSettings { CaptureHotkey = "PrintScreen", Format = ImageFormat.Jpeg, ToolStyles = new() { [ToolKind.Pen] = new(0x123456, 9) } });
            var loaded = new SettingsStore(folder).Load();
            Assert.Equal(("PrintScreen", ImageFormat.Jpeg), (loaded.CaptureHotkey, loaded.Format));

            Assert.Equal(new ToolStyle(0x123456, 9), loaded.ToolStyles[ToolKind.Pen]);

            File.WriteAllText(Path.Combine(folder, "settings.json"), "{ quebrado");
            Assert.Equal("Ctrl+Shift+S", new SettingsStore(folder).Load().CaptureHotkey);
            Assert.True(File.Exists(Path.Combine(folder, "settings.json.bak")));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Todos_os_textos_existem_no_arquivo_de_recursos()
    {
        foreach (var p in typeof(Texts).GetProperties(BindingFlags.Public | BindingFlags.Static))
            Assert.True((string)p.GetValue(null)! != p.Name, $"Falta o texto {p.Name}");
    }

    private static readonly HotkeyGesture PrintScreen = new(HotkeyModifiers.None, HotkeyGesture.PrintScreenKey);

    [Fact]
    public void PrintScreen_em_uso_avisa_e_oferece_as_configuracoes()
    {
        bool taken = true, opened = false;
        var vm = new HotkeyViewModel(HotkeyGesture.DefaultCapture, _ => true, () => taken, () => opened = true);
        vm.KeyPressed(PrintScreen.Modifiers, PrintScreen.VirtualKey);
        vm.SaveCommand.Execute(null);
        Assert.Equal(Texts.PrintScreenTaken, vm.Message);
        Assert.True(vm.ShowSettingsButton);
        Assert.Null(vm.Accepted);
        vm.OpenSettingsCommand.Execute(null);
        Assert.True(opened);

        taken = false; // o usuário desligou a opção no Windows
        vm.SaveCommand.Execute(null);
        Assert.Equal(PrintScreen, vm.Accepted);
    }

    [Fact]
    public void Atalho_ocupado_por_outro_programa_nao_e_aceito()
    {
        var vm = new HotkeyViewModel(HotkeyGesture.DefaultCapture, _ => false, () => false, () => { });
        vm.SaveCommand.Execute(null);
        Assert.Null(vm.Accepted);
        Assert.True(vm.HasMessage);
    }
}
