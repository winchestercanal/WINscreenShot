using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using WINsnap.Core.Geometry;
using WINsnap.Core.Overlay;

namespace WINsnap.App.Overlay.Toolbar;

public partial class ToolbarView : UserControl
{
    public ToolbarView() => InitializeComponent();

    /// <summary>Lê o tema claro ou escuro do Windows. Chamado a cada captura.</summary>
    public void ApplyTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        bool light = key?.GetValue("AppsUseLightTheme") is not 0;
        Set("BarBackground", light ? 0xFFF9F9F9 : 0xFF2C2C2C);
        Set("BarText", light ? 0xFF1B1B1B : 0xFFFFFFFF);
        Set("BarBorder", light ? 0xFFD0D0D0 : 0xFF4A4A4A);
        Set("BarHover", light ? 0xFFE6E6E6 : 0xFF404040);
        var accent = light ? SystemColors.AccentColorDark1 : SystemColors.AccentColorLight2;
        Set("BarAccent", (uint)(0xFF << 24 | accent.R << 16 | accent.G << 8 | accent.B));
        Set("BarAccentText", light ? 0xFFFFFFFF : 0xFF000000);

        void Set(string name, uint argb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            brush.Freeze();
            Resources[name] = brush;
        }
    }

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
    }

    // Cliques nos painéis não podem chegar à área de desenho.
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => e.Handled = true;
    protected override void OnMouseMove(MouseEventArgs e) => e.Handled = true;
}
