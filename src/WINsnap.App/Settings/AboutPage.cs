using CommunityToolkit.Mvvm.Input;
using WINsnap.App.Resources;
using WINsnap.Core;

namespace WINsnap.App.Settings;

public sealed partial class AboutPage(string version, Action<string> open) : ISettingsPage
{
    private static readonly string Licenses = Path.Combine(AppContext.BaseDirectory, "LICENCAS.txt");

    public string Title => Texts.PageAbout;
    public string Icon => "\uE946";
    public string Name => $"{AppInfo.Name} {version}";
    public bool HasLicenses => File.Exists(Licenses);

    [RelayCommand] private void OpenLicenses() => open(Licenses);
    [RelayCommand] private void OpenData() => open(Core.Settings.AppPaths.Data);
}
