using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINsnap.App.Resources;
using WINsnap.Core.Overlay;
using WINsnap.Core.Settings;
using WINsnap.Core.Translation;

namespace WINsnap.App.Translation;

public enum TranslationAction { Again, Allow, Configure, ToggleOnImage, CopyOriginal, CopyTranslation }

/// <summary>Painel com o original e a tradução ao lado da captura.</summary>
public sealed partial class TranslationPanelViewModel : ObservableObject
{
    private readonly OverlaySession _session;
    private readonly SettingsStore _settings;
    private readonly Action<TranslationAction> _run;
    private TranslationState? _shown;

    public TranslationPanelViewModel(OverlaySession session, SettingsStore settings, Action<TranslationAction> run)
    {
        (_session, _settings, _run) = (session, settings, run);
        Refresh();
    }

    [ObservableProperty] private string? _status;
    [ObservableProperty] private string? _original;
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
        Original = s.Original;
        HasOriginal = s.Blocks.Count > 0;
        Translated = s.Translated;
        Provider = s.Provider is { } p ? string.Format(Texts.TranslatedBy, p) : "";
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
