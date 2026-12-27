using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Shell;

/// <summary>Aviso rápido ao lado do mouse; não rouba o foco e some sozinho.</summary>
public static class Toast
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(1.4), RaiseDelay = TimeSpan.FromMilliseconds(80);

    public static void Show(string text, PixelColor? color, PixelPoint cursor, MonitorInfo monitor)
    {
        var body = Body(text, color);
        var popup = new Popup { AllowsTransparency = true, Placement = PlacementMode.AbsolutePoint, StaysOpen = true, IsHitTestVisible = false, Child = body };
        popup.IsOpen = true;
        nint handle = ((HwndSource)PresentationSource.FromVisual(body)).Handle;
        Move(monitor.Bounds.X, monitor.Bounds.Y); // assume o DPI do monitor antes de medir
        double scale = VisualTreeHelper.GetDpi(body).DpiScaleX;
        int w = (int)Math.Ceiling(body.ActualWidth * scale), h = (int)Math.Ceiling(body.ActualHeight * scale), gap = (int)(18 * scale);
        Move(Math.Clamp(cursor.X + gap, monitor.Bounds.X, Math.Max(monitor.Bounds.X, monitor.Bounds.Right - w)),
            Math.Clamp(cursor.Y + gap, monitor.Bounds.Y, Math.Max(monitor.Bounds.Y, monitor.Bounds.Bottom - h)));

        // A janela que recupera o foco pode ser "sempre no topo" e cobrir o aviso; por isso ele volta à frente em seguida.
        After(RaiseDelay, () => SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE));
        After(Duration, () => popup.IsOpen = false);

        void Move(int x, int y) => SetWindowPos(handle, 0, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static void After(TimeSpan delay, Action action)
    {
        var timer = new DispatcherTimer { Interval = delay };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    private static Border Body(string text, PixelColor? color) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(32, 32, 32)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(90, 90, 90)),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(10, 7, 12, 7),
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Children =
            {
                new Border { Visibility = color is null ? Visibility.Collapsed : Visibility.Visible, Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Brushes.White, Background = new SolidColorBrush(Color.FromRgb(color?.R ?? 0, color?.G ?? 0, color?.B ?? 0)) },
                new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(color is null ? 2 : 8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center },
            },
        },
    };
}
