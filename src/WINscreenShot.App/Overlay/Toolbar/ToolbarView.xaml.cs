using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Overlay;

namespace WINscreenShot.App.Overlay.Toolbar;

public partial class ToolbarView : UserControl
{
    public ToolbarView() => InitializeComponent();

    /// <summary>Lê o tema claro ou escuro do Windows. Chamado a cada captura.</summary>
    public void ApplyTheme() => BarTheme.Apply(Resources);

    /// <summary>Posiciona a barra junto à seleção, dentro do monitor.</summary>
    public void Place(DipRect selection, double screenWidth, double screenHeight, bool showOptions)
    {
        // Hidden em vez de Collapsed: reserva o espaço e a barra não pula quando as opções aparecem.
        Options.Visibility = showOptions ? Visibility.Visible : Visibility.Hidden;
        Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var p = ToolbarPlacement.Place(selection, screenWidth, screenHeight, DesiredSize.Width, DesiredSize.Height);
        Grid.SetRow(Bar, p.OptionsFirst ? 2 : 0);
        Grid.SetRow(Options, p.OptionsFirst ? 0 : 2);
        Canvas.SetLeft(this, p.X);
        Canvas.SetTop(this, p.Y);
        Area = new(p.X, p.Y, DesiredSize.Width, DesiredSize.Height);
    }

    /// <summary>Onde a barra está, com o espaço das opções.</summary>
    public DipRect Area { get; private set; }

    /// <summary>O conta-gotas foi pressionado; quem captura o mouse é a janela.</summary>
    public event Action? EyedropperPressed;

    private void OnEyedropperDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        EyedropperPressed?.Invoke();
    }

    // Cliques nos painéis não podem chegar à área de desenho.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseMove(MouseEventArgs e) => e.Handled = true;
}
