using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Core.Overlay;

/// <param name="OptionsFirst">true quando o painel de opções deve ficar acima da barra.</param>
public readonly record struct ToolbarPosition(double X, double Y, bool OptionsFirst);

public static class ToolbarPlacement
{
    private const double Gap = 10, Margin = 6;
    /// <summary>Espaço da etiqueta de medidas, que fica acima da seleção.</summary>
    private const double LabelSpace = 38;

    /// <summary>
    /// Abaixo da seleção; sem espaço, acima; sem espaço, dentro. Sempre inteira no monitor.
    /// A altura já inclui o painel de opções, para a barra não pular quando ele aparece.
    /// </summary>
    public static ToolbarPosition Place(DipRect selection, double screenWidth, double screenHeight, double width, double height)
    {
        double x = Clamp(selection.Right - width, screenWidth - width);
        if (selection.Bottom + Gap + height + Margin <= screenHeight) return new(x, selection.Bottom + Gap, false);
        if (selection.Y - LabelSpace - height >= Margin) return new(x, selection.Y - LabelSpace - height, true);
        x = Clamp(selection.Right - width - Gap, screenWidth - width);
        return new(x, Clamp(Math.Min(selection.Bottom, screenHeight) - height - Gap, screenHeight - height), true);
    }

    private static double Clamp(double v, double max) => Math.Max(Margin, Math.Min(v, max - Margin));
}
