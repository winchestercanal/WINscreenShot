using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.App.Translation;

public enum TranslationAction { Again, Allow, Configure, ToggleOnImage, Correct, CopyOriginal, CopyTranslation }

/// <summary>Um parágrafo lido, que o usuário pode corrigir.</summary>
public sealed class OriginalText(string read, string text, Action<OriginalText> changed) : ObservableObject
{
    private string _text = text;

    public string Read => read;
    public string Text
    {
        get => _text;
        set { if (SetProperty(ref _text, value)) changed(this); }
    }
}

/// <summary>Painel com o original e a tradução ao lado da captura.</summary>
public sealed partial class TranslationPanelViewModel : ObservableObject
{
    private readonly OverlaySession _session;
    private readonly SettingsStore _settings;
    private readonly Action<TranslationAction> _run;
    private readonly Action<string, string> _correct;
    private TranslationState? _shown;

    public TranslationPanelViewModel(OverlaySession session, SettingsStore settings, Action<TranslationAction> run, Action<string, string> correct)
    {
        (_session, _settings, _run, _correct) = (session, settings, run, correct);
        Refresh();
    }

    [ObservableProperty] private string? _status;
    [ObservableProperty] private IReadOnlyList<OriginalText> _originals = [];
    /// <summary>Há correções ainda não traduzidas.</summary>
    [ObservableProperty] private bool _hasCorrections;
    [ObservableProperty] private string? _translated;
    [ObservableProperty] private string _provider = "";
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private bool _needsConsent;
    [ObservableProperty] private bool _needsSetup;
    [ObservableProperty] private bool _canRepeat;
    [ObservableProperty] private bool _hasOriginal;
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private bool _isOnImage;
    [ObservableProperty] private string _targetName = "";

    public IReadOnlyList<Language> Languages => Language.Targets;

    public void Refresh()
    {
        IsOnImage = TranslationFlow.IsOnImage(_session);
        TargetName = string.Format(Texts.TranslateTo, Language.Find(_settings.Current.TranslationTarget).Name);
        var s = _session.Translation;
        if (ReferenceEquals(s, _shown)) return;
        _shown = s;
        Status = s.Phase switch
        {
            TranslationPhase.Reading => Texts.TextReading,
            TranslationPhase.Translating => Texts.Translating,
            TranslationPhase.Setup => Texts.TranslationSetup,
            TranslationPhase.Consent => string.Format(Texts.TranslationConsent, s.Detail),
            TranslationPhase.Empty => Texts.TextNone,
            TranslationPhase.Failed => s.Detail,
            _ => null,
        };
        IsWorking = s.Phase is TranslationPhase.Reading or TranslationPhase.Translating;
        NeedsConsent = s.Phase == TranslationPhase.Consent;
        NeedsSetup = s.Phase == TranslationPhase.Setup;
        CanRepeat = s.Phase is TranslationPhase.Done or TranslationPhase.Failed or TranslationPhase.Empty;
        IsDone = s.Phase == TranslationPhase.Done;
        // Manter os mesmos campos enquanto a tradução anda não tira o cursor do lugar.
        if (!s.Blocks.Select(b => b.Read).SequenceEqual(Originals.Select(o => o.Read))) Originals = [.. s.Blocks.Select(b => new OriginalText(b.Read, b.Text, OnCorrected))];
        ShowCorrections();
        HasOriginal = s.Blocks.Count > 0;
        Translated = s.Translated;
        Provider = s.Provider is { } p ? string.Format(Texts.TranslatedBy, p) : "";
    }

    private void OnCorrected(OriginalText original)
    {
        _correct(original.Read, original.Text);
        foreach (var same in Originals.Where(o => o.Read == original.Read)) same.Text = original.Text;
        ShowCorrections();
    }

    private void ShowCorrections() => HasCorrections = CanRepeat && Originals.Zip(_session.Translation.Blocks).Any(p => p.First.Text.Trim() != p.Second.Text);

    /// <summary>Enter em um campo corrigido.</summary>
    public void Submit()
    {
        if (HasCorrections) _run(TranslationAction.Correct);
    }

    [RelayCommand]
    private void Run(TranslationAction action) => _run(action);

    [RelayCommand]
    private void PickLanguage(Language language)
    {
        if (language.Code == _settings.Current.TranslationTarget) return;
        _settings.Save(_settings.Current with { TranslationTarget = language.Code });
        _run(TranslationAction.Again);
    }

    [RelayCommand]
    private void Close() => _session.CloseTranslation();
}
