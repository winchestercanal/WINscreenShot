using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINsnap.App.Resources;
using WINsnap.Core.Detection;
using WINsnap.Core.Settings;

namespace WINsnap.App.Sensitive;

public sealed partial class SensitiveOption(SensitiveKind kind, bool isOn) : ObservableObject
{
    [ObservableProperty] private bool _isOn = isOn;
    public SensitiveKind Kind => kind;
    public string Name => SensitiveNames.Of(kind);
}

public sealed partial class SensitiveSettingsViewModel(AppSettings settings, Action<Func<AppSettings, AppSettings>> save) : ObservableObject
{
    public IReadOnlyList<SensitiveOption> Options { get; } =
        [.. Enum.GetValues<SensitiveKind>().Where(k => k != SensitiveKind.Manual).Select(k => new SensitiveOption(k, !settings.SensitiveOff.Contains(k)))];

    [ObservableProperty] private string _terms = string.Join(Environment.NewLine, settings.SensitiveTerms);
    [ObservableProperty] private string _patterns = string.Join(Environment.NewLine, settings.SensitivePatterns);
    [ObservableProperty] private string? _error;

    public event Action? CloseRequested;

    [RelayCommand]
    private void Save()
    {
        var patterns = Lines(Patterns);
        if (patterns.Find(p => SensitiveDetector.TryParsePattern(p) is null) is { } invalid)
        {
            Error = string.Format(Texts.PatternInvalid, invalid);
            return;
        }
        save(s => s with { SensitiveOff = [.. Options.Where(o => !o.IsOn).Select(o => o.Kind)], SensitiveTerms = Lines(Terms), SensitivePatterns = patterns });
        CloseRequested?.Invoke();
    }

    private static List<string> Lines(string text) => [.. text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct()];
}
