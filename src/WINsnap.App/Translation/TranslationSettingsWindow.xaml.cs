using System.Windows;

namespace WINsnap.App.Translation;

public partial class TranslationSettingsWindow : Window
{
    private readonly TranslationSettingsViewModel _viewModel;

    public TranslationSettingsWindow(TranslationSettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = _viewModel = viewModel;
        viewModel.CloseRequested += Close;
    }

    // PasswordBox não permite ligação de dados, de propósito.
    private void OnKeyChanged(object sender, RoutedEventArgs e) => _viewModel.NewKey = KeyBox.Password;

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
