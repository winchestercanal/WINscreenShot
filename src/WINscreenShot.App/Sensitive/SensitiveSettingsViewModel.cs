using CommunityToolkit.Mvvm.ComponentModel;
using WINscreenShot.App.Resources;
using WINscreenShot.App.Settings;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Sensitive;

public sealed partial class SensitiveOption(SensitiveKind kind, bool isOn) : ObservableObject
{
    [ObservableProperty] private bool _isOn = isOn;
    public SensitiveKind Kind => kind;
    public string Name => SensitiveNames.Of(kind);
}

public sealed partial class SensitiveSettingsViewModel(AppSettings settings) : ObservableObject, ISettingsPage
{
    public string Title => Texts.SensitiveTitle;
    public string Icon => "\uEA18";

    public IReadOnlyList<SensitiveOption> Options { get; } =
        [.. Enum.GetValues<SensitiveKind>().Where(k => k != SensitiveKind.Manual).Select(k => new SensitiveOption(k, !settings.SensitiveOff.Contains(k)))];

    [ObservableProperty] private string _terms = string.Join(Environment.NewLine, settings.SensitiveTerms);
    [ObservableProperty] private string _patterns = string.Join(Environment.NewLine, settings.SensitivePatterns);
    [ObservableProperty] private string? _error;

    [ObservableProperty] private ToolKind _effect = settings.EffectiveSensitiveEffect;
    public IReadOnlyList<Choice<ToolKind>> Effects { get; } =
        [new(ToolKind.Bar, Texts.ToolBar), new(ToolKind.Mosaic, Texts.ToolMosaic), new(ToolKind.Blur, Texts.ToolBlur), new(ToolKind.Eraser, Texts.ToolEraser)];

    public bool Validate()
    {
        Error = Lines(Patterns).Find(p => SensitiveDetector.TryParsePattern(p) is null) is { } invalid ? string.Format(Texts.PatternInvalid, invalid) : null;
        return Error is null;
    }

    public AppSettings Apply(AppSettings s) => s with
    {
        SensitiveOff = [.. Options.Where(o => !o.IsOn).Select(o => o.Kind)],
        SensitiveEffect = Effect,
        SensitiveTerms = Lines(Terms),
        SensitivePatterns = Lines(Patterns),
    };

    private static List<string> Lines(string text) => [.. text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct()];
}
