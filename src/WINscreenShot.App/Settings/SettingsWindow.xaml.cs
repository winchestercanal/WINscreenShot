using System.Windows;
using WINscreenShot.App.Overlay.Toolbar;
using WINscreenShot.App.OcrLanguages;

namespace WINscreenShot.App.Settings;

public partial class SettingsWindow : Window
{
    public SettingsWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BarTheme.KeepReadable(this);
        DataContext = viewModel;
        viewModel.CloseRequested += Close;
        Activated += (_, _) => { foreach (var page in viewModel.Pages.OfType<OcrLanguagesViewModel>()) page.Refresh(); }; // ao voltar da instalação
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
