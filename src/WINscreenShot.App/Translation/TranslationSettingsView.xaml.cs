using System.Windows;
using System.Windows.Controls;

namespace WINscreenShot.App.Translation;

public partial class TranslationSettingsView : UserControl
{
    public TranslationSettingsView()
    {
        InitializeComponent();
        // Trocar de página recria a tela; o que foi digitado continua no modelo.
        Loaded += (_, _) => { if (DataContext is TranslationSettingsViewModel vm && KeyBox.Password != vm.NewKey) KeyBox.Password = vm.NewKey; };
    }

    // PasswordBox não permite ligação de dados, de propósito.
    private void OnKeyChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is TranslationSettingsViewModel vm) vm.NewKey = KeyBox.Password;
    }
}
