using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core;

namespace WINscreenShot.App.Settings;

public sealed partial class AboutPage(string version, Action<string> open, Action<string> openLink) : ISettingsPage
{
    private static readonly string Licenses = Path.Combine(AppContext.BaseDirectory, "LICENCAS.txt");

    public string Title => Texts.PageAbout;
    public string Icon => "\uE946";
    public string Name => $"{AppInfo.Name} {version}";
    public string Author => string.Format(Texts.AboutAuthor, AppInfo.Author);
    public string ChannelText => string.Format(Texts.AboutChannel, AppInfo.Name);
    public string ChannelAddress => AppInfo.Channel.Replace("https://www.", "");
    public bool HasLicenses => File.Exists(Licenses);

    [RelayCommand] private void OpenChannel() => openLink(AppInfo.Channel);
    [RelayCommand] private void OpenLicenses() => open(Licenses);
    [RelayCommand] private void OpenData() => open(Core.Settings.AppPaths.Data);
}
