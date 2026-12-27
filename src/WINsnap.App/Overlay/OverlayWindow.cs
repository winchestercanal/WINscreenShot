using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WINsnap.Core;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Overlay;
using static WINsnap.App.NativeMethods;

namespace WINsnap.App.Overlay;

/// <summary>Cobre um monitor com a imagem congelada e repassa mouse e teclado para a sessão.</summary>
public sealed class OverlayWindow : Window
{
    private readonly Image _image = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly OverlayLayer _layer = new();
    private readonly nint _handle;
    private OverlaySession? _session;

    public OverlayWindow()
    {
        Title = AppInfo.Name;
        ThemeMode = ThemeMode.None;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Background = Brushes.Black;
        UseLayoutRounding = true;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Content = new Grid { Children = { _image, _layer } };
        _handle = new WindowInteropHelper(this).EnsureHandle();
        SetAttribute(DWMWA_TRANSITIONS_FORCEDISABLED, true);
    }

    public event Action<Key, ModifierKeys>? KeyPressed;

    public MonitorInfo? Monitor { get; private set; }

    /// <summary>Prepara e mostra a janela ainda invisível ao usuário (oculta pelo DWM).</summary>
    public void Attach(OverlaySession session, MonitorFrame frame, BitmapSource image)
    {
        Detach();
        Monitor = frame.Monitor;
        _session = session;
        session.Changed += OnSessionChanged;
        _image.Source = image;
        SetCloaked(true);
        Place();
        Show();
        Place(); // a troca de DPI ao mudar de monitor pode ter alterado o tamanho
        ApplyDpi();
        _layer.Attach(session, frame.Monitor);
        OnSessionChanged();
    }

    public void Detach()
    {
        if (_session is not null) _session.Changed -= OnSessionChanged;
        _session = null;
        _image.Source = null;
        _layer.Detach();
    }

    public void SetCloaked(bool cloaked) => SetAttribute(DWMWA_CLOAK, cloaked);

    public void Conceal()
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (IsVisible) Hide();
    }

    public void TakeFocus()
    {
        SetForegroundWindow(_handle);
        Activate();
        Focus();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyDpi();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_session is null) return;
        CaptureMouse();
        _session.PointerDown(MessagePosition);
    }

    protected override void OnMouseMove(MouseEventArgs e) => _session?.PointerMove(MessagePosition);

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return;
        ReleaseMouseCapture();
        _session?.PointerUp(MessagePosition);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;
        KeyPressed?.Invoke(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Alt+F4 chega como tecla; as janelas são reutilizadas e só fecham com o app.
        if (Application.Current is { } app && !app.Dispatcher.HasShutdownStarted) e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnSessionChanged()
    {
        if (_session is null) return;
        _layer.Refresh();
        Cursor = _session.HandleAtCursor switch
        {
            SelectionHandle.Move => Cursors.SizeAll,
            SelectionHandle.Left or SelectionHandle.Right => Cursors.SizeWE,
            SelectionHandle.Top or SelectionHandle.Bottom => Cursors.SizeNS,
            SelectionHandle.Left | SelectionHandle.Top or SelectionHandle.Right | SelectionHandle.Bottom => Cursors.SizeNWSE,
            SelectionHandle.Right | SelectionHandle.Top or SelectionHandle.Left | SelectionHandle.Bottom => Cursors.SizeNESW,
            _ => Cursors.Cross,
        };
    }

    private void Place()
    {
        var b = Monitor!.Bounds;
        SetWindowPos(_handle, 0, b.X, b.Y, b.Width, b.Height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    /// <summary>Um pixel da captura ocupa exatamente um pixel do monitor.</summary>
    private void ApplyDpi()
    {
        if (Monitor is null) return;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        _image.Width = Monitor.Bounds.Width / scale;
        _image.Height = Monitor.Bounds.Height / scale;
        _layer.Scale = scale;
    }

    private void SetAttribute(int attribute, bool value) => DwmSetWindowAttribute(_handle, attribute, value ? 1 : 0, 4);
}
