using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINsnap.App.Resources;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Settings;
using WINsnap.Core.Translation;
using WINsnap.Translation;

namespace WINsnap.App.Translation;

public sealed partial class TranslationSettingsViewModel(AppSettings settings, TranslatorFactory translators, Action<Func<AppSettings, AppSettings>> save, Action<string> openLink) : ObservableObject
{
    /// <summary>Planos da API, onde se cria a conta. A conta do tradutor do site não serve.</summary>
    public const string DeepLPlansPage = "https://www.deepl.com/pt-BR/pro#api";
    /// <summary>Página das chaves na conta. O DeepL pede para entrar ou criar a conta antes, se for preciso.</summary>
    public const string DeepLKeyPage = "https://www.deepl.com/your-account/keys";
    private const string TestPhrase = "Good morning";
    private readonly bool _hasSavedKey = SecretProtector.Unprotect(settings.DeepLKey) is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseOllama))]
    private bool _useDeepL = settings.TranslationProvider == TranslationProvider.DeepL;

    [ObservableProperty] private Language _target = Language.Find(settings.TranslationTarget);
    [ObservableProperty] private string _server = settings.OllamaServer;
    [ObservableProperty] private string _model = settings.OllamaModel;
    [ObservableProperty] private IReadOnlyList<string> _models = [];
    [ObservableProperty] private string? _message;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeyNote))]
    private bool _removeKey;

    public bool UseOllama
    {
        get => !UseDeepL;
        set => UseDeepL = !value;
    }

    /// <summary>Chave digitada agora. Vazia mantém a que já está salva.</summary>
    public string NewKey { get; set; } = "";
    public bool HasSavedKey => _hasSavedKey;
    /// <summary>Quem ainda não tem chave já vê o passo a passo aberto.</summary>
    public bool ShowSteps { get; set; } = SecretProtector.Unprotect(settings.DeepLKey) is null;
    public string KeyNote => _hasSavedKey && !RemoveKey ? Texts.DeepLKeySaved : Texts.DeepLKeyNote;
    public IReadOnlyList<Language> Languages => Language.Targets;

    public event Action? CloseRequested;

    private AppSettings Apply(AppSettings s) => s with
    {
        TranslationProvider = UseDeepL ? TranslationProvider.DeepL : TranslationProvider.Ollama,
        TranslationTarget = Target.Code,
        DeepLKey = NewKey.Trim() is { Length: > 0 } key ? SecretProtector.Protect(key) : RemoveKey ? null : s.DeepLKey,
        OllamaServer = Server.Trim(),
        OllamaModel = Model.Trim(),
    };

    [RelayCommand]
    private void Save()
    {
        if (UseOllama && TranslatorFactory.ParseServer(Server) is null)
        {
            Message = Texts.OllamaServerInvalid;
            return;
        }
        save(Apply);
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void OpenPage(string address)
    {
        try { openLink(address); }
        catch (Exception e)
        {
            Log.Error("Abrir o navegador", e);
            Message = string.Format(Texts.LinkOpenFailed, address);
        }
    }

    /// <summary>Traduz uma frase fixa com o que está na tela, sem salvar.</summary>
    [RelayCommand]
    private async Task TestAsync()
    {
        if (translators.Create(Apply(settings)) is not { } translator)
        {
            Message = UseDeepL ? Texts.TestNeedsKey : Texts.TestNeedsModel;
            return;
        }
        Message = Texts.Testing;
        await ReportAsync(async () =>
        {
            var result = await translator.TranslateAsync([TestPhrase], Target, CancellationToken.None);
            return string.Format(Texts.TestWorked, TestPhrase, result.Texts[0]);
        });
    }

    [RelayCommand]
    private async Task ListModelsAsync()
    {
        if (TranslatorFactory.ParseServer(Server) is not { } server)
        {
            Message = Texts.OllamaServerInvalid;
            return;
        }
        Message = Texts.Testing;
        await ReportAsync(async () =>
        {
            Models = [.. (await translators.ListModelsAsync(server, CancellationToken.None)).Select(m => m.Name)];
            if (Model.Length == 0 && Models.Count > 0) Model = Models[0];
            return Models.Count == 0 ? Texts.OllamaNoModels : string.Format(Texts.OllamaModelsFound, Models.Count);
        });
    }

    private async Task ReportAsync(Func<Task<string>> action)
    {
        try { Message = await action(); }
        catch (TranslationException e)
        {
            Log.Info($"Teste de tradução: {e.Message}");
            Message = TranslationFlow.Describe(e.Error);
        }
        catch (Exception e)
        {
            Log.Error("Teste de tradução", e);
            Message = Texts.TranslationFailed;
        }
    }
}
