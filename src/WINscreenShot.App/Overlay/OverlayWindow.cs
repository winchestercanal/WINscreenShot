using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WINscreenShot.App.Palette;
using WINscreenShot.App.Overlay.Toolbar;
using WINscreenShot.App.Translation;
using WINscreenShot.Core;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Imaging.Redaction;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Overlay;

/// <summary>Cobre um monitor com a imagem congelada e repassa mouse e teclado para a sessão.</summary>
public sealed class OverlayWindow : Window
{
    private readonly Image _image = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly OverlayLayer _layer = new() { Focusable = true, FocusVisualStyle = null };
    private readonly ToolbarView _toolbar = new() { Visibility = Visibility.Collapsed };
    private readonly InlineTextEditor _text = new();
    private readonly TranslationPanel _translation = new() { Visibility = Visibility.Collapsed };
    private readonly ColorPanel _colors = new() { Visibility = Visibility.Collapsed };
    private double _scale = 1;
    private readonly nint _handle;
    private OverlaySession? _session;
    private bool _panning;
    /// <summary>Onde o botão direito ou o do meio foi pressionado, enquanto ainda pode ser um clique.</summary>
    private (MouseButton Button, PixelPoint At)? _click;
    private int _wheel;
    private const double ClickReachDip = 4;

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
        Content = new Grid { Children = { _image, _layer, new Canvas { Children = { _text, _translation, _toolbar, _colors } } } };
        _toolbar.EyedropperPressed += PressEyedropper;
        _handle = new WindowInteropHelper(this).EnsureHandle();
        SetAttribute(DWMWA_TRANSITIONS_FORCEDISABLED, true);
    }

    public event Action<Key, ModifierKeys>? KeyPressed;

    public MonitorInfo? Monitor { get; private set; }

    /// <summary>Prepara e mostra a janela ainda invisível ao usuário (oculta pelo DWM).</summary>
    public void Attach(OverlaySession session, RedactionLayer redactions, ToolbarViewModel toolbar, TranslationPanelViewModel translation, ColorPanelViewModel colors, MonitorFrame frame, BitmapSource image)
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
        _layer.Attach(session, redactions, frame.Monitor);
        _text.Attach(session);
        _toolbar.DataContext = toolbar;
        _toolbar.ApplyTheme();
        _translation.DataContext = translation;
        _translation.ApplyTheme();
        _colors.DataContext = colors;
        _colors.ApplyTheme();
        OnSessionChanged();
    }

    public void Detach()
    {
        if (_session is not null) _session.Changed -= OnSessionChanged;
        _session = null;
        _panning = false;
        _click = null;
        _image.Source = null;
        _layer.Detach();
        _text.Attach(null);
        _toolbar.DataContext = null;
        _toolbar.Visibility = Visibility.Collapsed;
        _translation.DataContext = null;
        _translation.Visibility = Visibility.Collapsed;
        _colors.DataContext = null;
        _colors.Visibility = Visibility.Collapsed;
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
        LeaveTextBox();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        ApplyDpi();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_session is null) return;
        if (!_session.Sampling) LeaveTextBox(); // o texto em digitação continua depois do conta-gotas
        _panning = false;
        _click = null;
        CaptureMouse();
        _session.PointerDown(MessagePosition, e.ClickCount == 2);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_panning) _session?.PanTo(MessagePosition);
        else _session?.PointerMove(MessagePosition, Constrain);
    }

    /// <summary>A janela captura o mouse já no botão, para o arrasto terminar em qualquer pixel de qualquer monitor.</summary>
    private void PressEyedropper()
    {
        if (_toolbar.DataContext is not ToolbarViewModel toolbar || !CaptureMouse()) return;
        (_panning, _click) = (false, null);
        toolbar.BeginSampling(MessagePosition);
    }

    private bool IsOverPanel => _toolbar.IsMouseOver || _translation.IsMouseOver || _colors.IsMouseOver;

    /// <summary>Direito e do meio agem ao soltar: fechar a captura antes mandaria o fim do clique para o programa de baixo. Com zoom, arrastar com o do meio move a imagem.</summary>
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton is not (MouseButton.Middle or MouseButton.Right) || IsMouseCaptured || IsOverPanel || _session is not { } session || !CaptureMouse()) return;
        if (!session.Sampling) LeaveTextBox();
        _click = (e.ChangedButton, MessagePosition);
        if (e.ChangedButton != MouseButton.Middle || !session.View.IsZoomed) return;
        _panning = true;
        session.BeginPan(MessagePosition);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_click is not { } click || click.Button != e.ChangedButton) return;
        (_click, _panning) = (null, false);
        ReleaseMouseCapture();
        var p = MessagePosition;
        if (Math.Max(Math.Abs(p.X - click.At.X), Math.Abs(p.Y - click.At.Y)) >= ClickReachDip * _scale) return; // foi um arrasto
        if (click.Button == MouseButton.Right) _session?.RightClick(p);
        else _session?.OpenPalette(p);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (_translation.IsMouseOver) return; // os textos do painel rolam
        e.Handled = true;
        _wheel += e.Delta; // mouses de alta resolução mandam frações de um passo
        int steps = _wheel / Mouse.MouseWheelDeltaForOneLine;
        _wheel -= steps * Mouse.MouseWheelDeltaForOneLine;
        if (steps != 0) _session?.Zoom(MessagePosition, steps);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured || _click is not null) return;
        ReleaseMouseCapture();
        _session?.PointerUp(MessagePosition, Constrain);
    }

    /// <summary>Focar a própria janela devolveria o foco ao campo (ela é um escopo de foco); a camada de desenho não.</summary>
    private void LeaveTextBox() => _layer.Focus();

    private static bool Constrain => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (_session is { Sampling: true } sampling)
        {
            e.Handled = true;
            if (key is Key.Escape or ToolbarViewModel.EyedropperKey) sampling.EndSampling();
            return;
        }
        if (Keyboard.FocusedElement is TextBox { IsReadOnly: true } read)
        {
            // Texto do painel: só copiar e selecionar tudo são dele; o resto são atalhos da captura.
            if (key is Key.LeftCtrl or Key.RightCtrl || Keyboard.Modifiers == ModifierKeys.Control && (key == Key.A || key == Key.C && read.SelectionLength > 0)) return;
            LeaveTextBox();
        }
        else if (Keyboard.FocusedElement is TextBox box)
        {
            bool done = key == Key.Escape || key == Key.Enter && (!box.AcceptsReturn || Keyboard.Modifiers == ModifierKeys.Control);
            if (!done) return; // o campo trata a digitação, inclusive Ctrl+C e Ctrl+Z
            e.Handled = true;
            LeaveTextBox();
            if (key == Key.Enter && _translation.IsAncestorOf(box)) _translation.Submit();
            if (box == _text) _session?.Edit(a => a.FinishText());
            return;
        }
        e.Handled = true;
        KeyPressed?.Invoke(key, Keyboard.Modifiers);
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
        var view = _session.View.For(Monitor!, _scale);
        ApplyZoom(view);
        _layer.Refresh();
        PlaceToolbar(_session, view);
        PlaceColors(_session);
        _text.Sync(Monitor!, view);
        _text.IsHitTestVisible = !_session.Sampling;
        Cursor = _session.CursorShape switch
        {
            CursorShape.Text => Cursors.IBeam,
            CursorShape.Hand => Cursors.Hand,
            CursorShape.Move => Cursors.SizeAll,
            CursorShape.Horizontal => Cursors.SizeWE,
            CursorShape.Vertical => Cursors.SizeNS,
            CursorShape.DiagonalDown => Cursors.SizeNWSE,
            CursorShape.DiagonalUp => Cursors.SizeNESW,
            _ => Cursors.Cross,
        };
    }

    private void PlaceToolbar(OverlaySession session, MonitorInfo view)
    {
        bool visible = session.ShowToolbar && session.ToolbarMonitor == Monitor;
        _toolbar.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        _translation.Visibility = visible && session.TranslationOpen ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        var selection = session.Selection!.Value.Intersect(Monitor!.Bounds);
        var area = view.ToDip(selection.IsEmpty ? session.Selection.Value : selection);
        double width = Monitor.Bounds.Width / _scale, height = Monitor.Bounds.Height / _scale;
        _toolbar.Place(area, width, height, session.TextMode || session.ReviewMode || session.Annotations.StyleKind is not null);
        if (session.TranslationOpen) _translation.Place(area, _toolbar.Area, width, height);
    }

    private void PlaceColors(OverlaySession session)
    {
        bool visible = session.Palette is not null && MonitorLayout.At(session.Monitors, session.PaletteAt) == Monitor;
        bool opened = visible && _colors.Visibility != Visibility.Visible;
        _colors.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!opened) return;
        var bounds = Monitor!.Bounds;
        _colors.Place((session.PaletteAt.X - bounds.X) / _scale, (session.PaletteAt.Y - bounds.Y) / _scale, bounds.Width / _scale, bounds.Height / _scale);
    }

    private void ApplyZoom(MonitorInfo view)
    {
        double zoom = _scale / view.Scale;
        var matrix = zoom == 1 ? Matrix.Identity : new Matrix(zoom, 0, 0, zoom, (Monitor!.Bounds.X - view.Bounds.X) / view.Scale, (Monitor.Bounds.Y - view.Bounds.Y) / view.Scale);
        if (_image.RenderTransform.Value != matrix) _image.RenderTransform = new MatrixTransform(matrix);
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
        _scale = scale;
    }

    private void SetAttribute(int attribute, bool value) => DwmSetWindowAttribute(_handle, attribute, value ? 1 : 0, 4);
}
