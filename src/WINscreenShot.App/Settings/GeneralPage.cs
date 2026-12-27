using CommunityToolkit.Mvvm.ComponentModel;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Settings;

public sealed record Choice<T>(T Value, string Name);

public sealed partial class GeneralPage(AppSettings settings, bool autoStart, Action<bool> setAutoStart) : ObservableObject, ISettingsPage
{
    private readonly bool _autoStartBefore = autoStart;

    [ObservableProperty] private AppTheme _theme = settings.Theme;
    [ObservableProperty] private bool _autoStart = autoStart;

    public string Title => Texts.PageGeneral;
    public string Icon => "\uE713";
    public IReadOnlyList<Choice<AppTheme>> Themes { get; } =
        [new(AppTheme.System, Texts.ThemeSystem), new(AppTheme.Light, Texts.ThemeLight), new(AppTheme.Dark, Texts.ThemeDark)];

    public AppSettings Apply(AppSettings s) => s with { Theme = Theme };

    public void Commit()
    {
        if (AutoStart != _autoStartBefore) setAutoStart(AutoStart);
    }
}
