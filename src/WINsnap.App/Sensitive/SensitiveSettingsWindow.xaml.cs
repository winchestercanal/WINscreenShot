using System.Windows;

namespace WINsnap.App.Sensitive;

public partial class SensitiveSettingsWindow : Window
{
    public SensitiveSettingsWindow(SensitiveSettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += Close;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
