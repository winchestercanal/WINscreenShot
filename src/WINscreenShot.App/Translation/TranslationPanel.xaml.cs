using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using WINscreenShot.App.Overlay.Toolbar;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.App.Translation;

public partial class TranslationPanel : UserControl
{
    /// <summary>Altura do painel sem os dois textos.</summary>
    private const double Frame = 190, MinBox = 48, MaxBox = 320;

    public static readonly DependencyProperty BoxHeightProperty =
        DependencyProperty.Register(nameof(BoxHeight), typeof(double), typeof(TranslationPanel), new PropertyMetadata(200.0));

    public TranslationPanel()
    {
        InitializeComponent();
        // O conteúdo muda conforme a tradução avança; o tamanho que o próprio ajuste deixou não conta.
        SizeChanged += (_, e) => { if (e.NewSize != _arranged) Arrange(); };
    }

    /// <summary>Altura máxima de cada texto; o resto rola.</summary>
    public double BoxHeight
    {
        get => (double)GetValue(BoxHeightProperty);
        set => SetValue(BoxHeightProperty, value);
    }

    public void Submit() => (DataContext as TranslationPanelViewModel)?.Submit();

    /// <summary>Cada campo ficaria com a roda do mouse para si; quem rola é a lista.</summary>
    private void OnOriginalsWheel(object sender, MouseWheelEventArgs e)
    {
        Originals.ScrollToVerticalOffset(Originals.VerticalOffset - e.Delta / 2.5);
        e.Handled = true;
    }

    public void ApplyTheme() => BarTheme.Apply(Resources);

    private (DipRect Selection, DipRect Toolbar, double Width, double Height) _around;
    private bool _arranging;
    private Size _arranged;

    public void Place(DipRect selection, DipRect toolbar, double screenWidth, double screenHeight)
    {
        var around = (selection, toolbar, screenWidth, screenHeight);
        if (around == _around) return;
        _around = around;
        Arrange();
    }

    /// <summary>Em telas baixas os textos encolhem para o painel não ficar sob a barra.</summary>
    private void Arrange()
    {
        if (_arranging || _around.Width <= 0) return;
        _arranging = true;
        var (selection, bar, width, height) = _around;
        for (double box = Math.Clamp((height - Frame) / 2, MinBox, MaxBox); ; box = Math.Max(MinBox, box - 40))
        {
            BoxHeight = box;
            UpdateLayout(); // Measure sozinho não percebe mudanças nos elementos de dentro
            var (x, y) = PanelPlacement.Place(selection, bar, width, height, ActualWidth, ActualHeight);
            Canvas.SetLeft(this, x);
            Canvas.SetTop(this, y);
            bool overBar = x < bar.Right && bar.X < x + ActualWidth && y < bar.Bottom && bar.Y < y + ActualHeight;
            if (!overBar || box <= MinBox) break;
        }
        _arranged = new(ActualWidth, ActualHeight);
        _arranging = false;
    }

    private void OnLanguageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not TranslationPanelViewModel vm) return;
        var menu = new ContextMenu { PlacementTarget = LanguageButton, Placement = PlacementMode.Bottom };
        foreach (Language language in vm.Languages) menu.Items.Add(new MenuItem { Header = language.Name, Command = vm.PickLanguageCommand, CommandParameter = language });
        menu.IsOpen = true;
    }

    // Cliques no painel não podem chegar à área de desenho.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseMove(MouseEventArgs e) => e.Handled = true;
}
