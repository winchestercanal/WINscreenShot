using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.App.Settings;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.App.OcrLanguages;

public sealed record OcrLanguageItem(string Tag, string Name, bool IsInstalled)
{
    public bool CanInstall => !IsInstalled;
    public string Status => IsInstalled ? Texts.OcrInstalled : Texts.OcrNotInstalled;
}

/// <summary>Mostra os idiomas que o OCR do Windows precisa ter e abre a instalação dos que faltam.</summary>
public sealed partial class OcrLanguagesViewModel : ObservableObject, ISettingsPage
{
    public string Title => Texts.PageOcr;
    public string Icon => "\uE8D2";

    private readonly IOcrEngine _engine;

    public OcrLanguagesViewModel(IOcrEngine engine)
    {
        _engine = engine;
        Refresh();
    }

    [ObservableProperty] private IReadOnlyList<OcrLanguageItem> _languages = [];
    [ObservableProperty] private string _message = Texts.OcrLanguagesNote;

    public void Refresh()
    {
        var installed = _engine.InstalledLanguages;
        Languages = [Item("pt-BR", Texts.LanguagePortuguese), Item("en-US", Texts.LanguageEnglish)];

        OcrLanguageItem Item(string tag, string name) =>
            new(tag, name, installed.Any(l => l.StartsWith(tag[..2], StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>O pacote é um recurso do Windows: quem baixa e instala é o próprio sistema, com a permissão do usuário.</summary>
    [RelayCommand]
    private void Install(OcrLanguageItem language)
    {
        var command = $"Add-WindowsCapability -Online -Name 'Language.OCR~~~{language.Tag}~0.0.1.0'; Read-Host '{Texts.OcrInstallDone}'";
        try
        {
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{command}\"") { UseShellExecute = true, Verb = "runas" })?.Dispose();
            Message = Texts.OcrInstallStarted;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Log.Error("Instalação do idioma de OCR", e);
            Message = Texts.OcrInstallFailed;
        }
    }
}
