using System.Windows;
using WINsnap.App.Overlay.Toolbar;
using WINsnap.App.OcrLanguages;

namespace WINsnap.App.Settings;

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
