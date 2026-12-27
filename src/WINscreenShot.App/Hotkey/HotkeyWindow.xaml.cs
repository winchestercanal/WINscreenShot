using System.Windows;
using WINscreenShot.App.Overlay.Toolbar;
using System.Windows.Input;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Hotkey;

public partial class HotkeyWindow : Window
{
    private readonly HotkeyViewModel _viewModel;

    public HotkeyWindow(HotkeyViewModel viewModel)
    {
        InitializeComponent();
        BarTheme.KeepReadable(this);
        DataContext = _viewModel = viewModel;
        viewModel.CloseRequested += Close;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin) return;
        e.Handled = true;
        if (key == Key.Escape) Close();
        else if (key == Key.Enter && _viewModel.SaveCommand.CanExecute(null)) _viewModel.SaveCommand.Execute(null);
        else Send(key);
    }

    /// <summary>O Windows só entrega o PrintScreen ao soltar a tecla.</summary>
    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        if ((e.Key == Key.System ? e.SystemKey : e.Key) == Key.Snapshot) Send(Key.Snapshot);
    }

    private void Send(Key key)
    {
        var m = Keyboard.Modifiers;
        var modifiers = (m.HasFlag(ModifierKeys.Control) ? HotkeyModifiers.Ctrl : 0)
            | (m.HasFlag(ModifierKeys.Shift) ? HotkeyModifiers.Shift : 0)
            | (m.HasFlag(ModifierKeys.Alt) ? HotkeyModifiers.Alt : 0)
            | (m.HasFlag(ModifierKeys.Windows) ? HotkeyModifiers.Win : 0);
        _viewModel.KeyPressed(modifiers, KeyInterop.VirtualKeyFromKey(key));
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();
}
