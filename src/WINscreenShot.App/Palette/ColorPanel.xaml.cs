using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WINscreenShot.App.Overlay.Toolbar;

namespace WINscreenShot.App.Palette;

public partial class ColorPanel : UserControl
{
    private const double Gap = 12, Edge = 8;

    public ColorPanel() => InitializeComponent();

    public void ApplyTheme() => BarTheme.Apply(Resources);

    /// <summary>Ao lado do ponto clicado, sem cobri-lo e sem sair da tela.</summary>
    public void Place(double x, double y, double screenWidth, double screenHeight)
    {
        UpdateLayout();
        double left = x + Gap + ActualWidth > screenWidth - Edge ? x - Gap - ActualWidth : x + Gap;
        Canvas.SetLeft(this, Math.Max(Edge, left));
        Canvas.SetTop(this, Math.Max(Edge, Math.Min(y + Gap, screenHeight - ActualHeight - Edge)));
    }

    // Cliques no painel não podem chegar à área de desenho.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseMove(MouseEventArgs e) => e.Handled = true;
}
