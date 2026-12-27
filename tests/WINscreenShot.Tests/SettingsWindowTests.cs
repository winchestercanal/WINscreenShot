using OpenCvSharp;
using WINscreenShot.App.Sensitive;
using WINscreenShot.App.Settings;
using WINscreenShot.App.Translation;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Settings;
using WINscreenShot.Imaging;
using WINscreenShot.Translation;

namespace WINscreenShot.Tests;

public class SettingsWindowTests
{
    private static (SettingsViewModel Vm, Func<AppSettings> Saved, Func<bool> Closed) Open(AppSettings start, params ISettingsPage[] pages)
    {
        var current = start;
        bool closed = false;
        var vm = new SettingsViewModel(pages, change => current = change(current));
        vm.CloseRequested += () => closed = true;
        return (vm, () => current, () => closed);
    }

    [Fact]
    public void Salvar_sem_mexer_em_nada_mantem_tudo()
    {
        var start = new AppSettings
        {
            SaveFolder = @"D:\Capturas", FileNamePattern = "x_{ss}", Format = ImageFormat.Webp, Theme = AppTheme.Dark, SaveOnCopy = true, NotifySaved = false,
            SensitiveOff = [SensitiveKind.Email], SensitiveTerms = ["abc"], SensitiveEffect = ToolKind.Blur, TranslationTarget = "en-US", OllamaModel = "m", DeepLKey = SecretProtector.Protect("chave"),
        };
        bool autoStart = false;
        var (vm, saved, closed) = Open(start, new GeneralPage(start, true, _ => autoStart = true), new ShortcutsPage([new("a", start.EffectiveTextHotkey, (s, g) => s with { TextHotkey = g })], (_, _, _) => null),
            new SavingPage(start, _ => null), new SensitiveSettingsViewModel(start), new TranslationSettingsViewModel(start, new TranslatorFactory(), _ => { }));
        vm.SaveCommand.Execute(null);

        Assert.True(closed());
        Assert.False(autoStart); // só mexe na inicialização se a opção mudou
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(start), System.Text.Json.JsonSerializer.Serialize(saved()));
    }

    [Fact]
    public void Erro_leva_a_pagina_e_nada_e_salvo()
    {
        var start = new AppSettings();
        var saving = new SavingPage(start, _ => null) { Folder = "capturas" };
        var general = new GeneralPage(start, false, _ => { }) { Theme = AppTheme.Dark };
        var (vm, saved, closed) = Open(start, general, saving);
        vm.SaveCommand.Execute(null);
        Assert.Same(saving, vm.Selected);
        Assert.NotNull(saving.Message);
        Assert.False(closed());
        Assert.Equal(AppTheme.System, saved().Theme);

        saving.Folder = @"C:\Capturas";
        vm.SaveCommand.Execute(null);
        Assert.True(closed());
        Assert.Equal((AppTheme.Dark, @"C:\Capturas"), (saved().Theme, saved().SaveFolder));
    }

    [Fact]
    public void Expressao_invalida_nao_e_salva()
    {
        var page = new SensitiveSettingsViewModel(new()) { Patterns = "([" };
        Assert.False(page.Validate());
        Assert.NotNull(page.Error);
        page.Patterns = @"\d{4}";
        Assert.True(page.Validate());
        Assert.Equal([@"\d{4}"], page.Apply(new()).SensitivePatterns);
    }

    [Fact]
    public void Pasta_e_nome_vazios_voltam_ao_padrao()
    {
        var page = new SavingPage(new() { SaveFolder = @"D:\x" }, _ => null) { Folder = " ", Pattern = "" };
        Assert.True(page.Validate());
        var s = page.Apply(new());
        Assert.Null(s.SaveFolder);
        Assert.Equal(new AppSettings().FileNamePattern, s.FileNamePattern);
        page.Folder = new AppSettings().EffectiveSaveFolder;
        Assert.Null(page.Apply(new()).SaveFolder);
        page.Pattern = "tela_{yyyy}";
        page.Format = ImageFormat.Webp;
        Assert.Contains($"tela_{DateTime.Now:yyyy}.webp", page.Example);
    }

    [Fact]
    public void Atalho_novo_conhece_os_dos_outros()
    {
        IReadOnlyList<HotkeyGesture>? taken = null;
        var f8 = new HotkeyGesture(HotkeyModifiers.None, 0x77);
        ShortcutRow a = new("a", HotkeyGesture.DefaultCapture, (s, g) => s with { CaptureHotkey = g }), b = new("b", HotkeyGesture.DefaultText, (s, g) => s with { TextHotkey = g });
        var page = new ShortcutsPage([a, b], (_, _, others) => { taken = others; return f8; });
        page.ChangeCommand.Execute(a);
        Assert.Equal([HotkeyGesture.DefaultText], taken);
        var s = page.Apply(new());
        Assert.Equal((f8, HotkeyGesture.DefaultText), (s.EffectiveCaptureHotkey, s.EffectiveTextHotkey));
    }

    [Fact]
    public void Sobre_abre_o_canal()
    {
        string? link = null;
        var page = new AboutPage("1.0", _ => { }, l => link = l);
        page.OpenChannelCommand.Execute(null);
        Assert.Equal("https://www.youtube.com/@winchestercanal", link);
        Assert.Equal("youtube.com/@winchestercanal", page.ChannelAddress);
    }

    [Fact]
    public void Pasta_ao_lado_do_programa_torna_portatil()
    {
        string program = Directory.CreateTempSubdirectory("winscreenshot").FullName;
        try
        {
            Assert.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppPaths.Resolve(null, program));
            string data = Directory.CreateDirectory(Path.Combine(program, AppPaths.PortableFolder)).FullName;
            Assert.Equal(data, AppPaths.Resolve(null, program));
            Assert.Equal("x", AppPaths.Resolve("x", program));
        }
        finally { Directory.Delete(program, true); }
    }

    [Fact]
    public void Webp_guarda_os_pixels_exatos_e_mais_nada()
    {
        var image = new PixelBuffer(97, 61);
        new Random(5).NextBytes(image.Data);
        var bytes = ImageExporter.Encode(image, ImageFormat.Webp);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.DoesNotContain("EXIF", System.Text.Encoding.ASCII.GetString(bytes));
        using var back = Cv2.ImDecode(bytes, ImreadModes.Color);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                var p = back.At<Vec3b>(y, x);
                int i = y * image.Stride + x * 4;
                Assert.Equal((image.Data[i], image.Data[i + 1], image.Data[i + 2]), (p.Item0, p.Item1, p.Item2));
            }
        Assert.Equal(ImageFormat.Webp, ImageExporter.FormatFromPath("a.WEBP"));
    }
}
