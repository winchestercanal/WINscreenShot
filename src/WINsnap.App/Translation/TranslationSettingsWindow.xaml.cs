using System.Windows;
using WINsnap.App.Overlay.Toolbar;
using WINsnap.Core.Settings;

namespace WINsnap.App.Translation;

/// <summary>As configurações da tradução abertas de dentro de uma captura.</summary>
public partial class TranslationSettingsWindow : Window
{
    private readonly TranslationSettingsViewModel _viewModel;
    private readonly Action<Func<AppSettings, AppSettings>> _save;

    public TranslationSettingsWindow(TranslationSettingsViewModel viewModel, Action<Func<AppSettings, AppSettings>> save)
    {
        InitializeComponent();
        BarTheme.KeepReadable(this);
        DataContext = _viewModel = viewModel;
        _save = save;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.Validate()) return;
        _save(_viewModel.Apply);
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
