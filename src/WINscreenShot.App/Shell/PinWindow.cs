using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using WINscreenShot.App.Resources;
using WINscreenShot.Core;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Imaging;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Shell;

/// <summary>Captura fixada: sempre no topo, em tamanho real. Arrastar move; duplo clique ou Esc fecha.</summary>
public sealed class PinWindow : Window
{
    private const int SmallCorners = 3;

    private readonly PixelBuffer _pixels;
    private readonly Image _image;

    public PinWindow(PixelBuffer pixels, Action<PixelBuffer> copy, Action<PixelBuffer> save)
    {
        _pixels = pixels;
        ThemeMode = ThemeMode.None;
        Title = AppInfo.Name;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Cursor = Cursors.SizeAll;
        ToolTip = Texts.PinTip;
        ToolTipService.SetInitialShowDelay(this, 900);
        _image = new Image { Source = ImageExporter.ToBitmapSource(pixels), Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Content = _image;
        ContextMenu = new ContextMenu
        {
            Items =
            {
                Item(Texts.PinCopy, () => copy(pixels), "Ctrl+C"),
                Item(Texts.PinSave, () => save(pixels), "Ctrl+S"),
                new Separator(),
                Item(Texts.PinClose, Close, "Esc"),
            },
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C) copy(pixels);
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S) save(pixels);
        };
    }

    public void ShowAt(PixelPoint position)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        DwmSetWindowAttribute(handle, DWMWA_WINDOW_CORNER_PREFERENCE, SmallCorners, 4); // traz a sombra e a borda do Windows
        SetWindowPos(handle, 0, position.X, position.Y, _pixels.Width, _pixels.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        Show();
        SetWindowPos(handle, 0, position.X, position.Y, _pixels.Width, _pixels.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        Activate();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) Close();
        else DragMove();
    }

    /// <summary>Ao trocar de monitor, continua com um pixel da captura por pixel da tela.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Width = _pixels.Width / newDpi.DpiScaleX;
        Height = _pixels.Height / newDpi.DpiScaleY;
    }

    private static MenuItem Item(string header, Action action, string gesture)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture };
        item.Click += (_, _) => action();
        return item;
    }
}
