using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Core.Overlay;

public static class PanelPlacement
{
    private const double Gap = 12, Margin = 8;

    /// <summary>Ao lado da seleção, sem cobrir a barra; quando não cabe, cobre o mínimo possível da seleção.</summary>
    public static (double X, double Y) Place(DipRect selection, DipRect toolbar, double screenWidth, double screenHeight, double width, double height)
    {
        double maxX = Math.Max(Margin, screenWidth - width - Margin), maxY = Math.Max(Margin, screenHeight - height - Margin);
        double[] xs = [selection.Right + Gap, selection.X - Gap - width, maxX, Margin];
        double[] ys = [selection.Y, toolbar.Bottom + Gap, toolbar.Y - Gap - height, Margin, maxY];
        var best = (X: maxX, Y: Margin);
        double lowest = double.MaxValue;
        foreach (double wantedX in xs)
            foreach (double wantedY in ys)
            {
                double x = Math.Clamp(wantedX, Margin, maxX), y = Math.Clamp(wantedY, Margin, maxY);
                double cost = Overlap(toolbar) * 10 + Overlap(selection);
                if (cost < lowest) (best, lowest) = ((x, y), cost);

                double Overlap(DipRect r) => Math.Max(0, Math.Min(x + width, r.Right) - Math.Max(x, r.X)) * Math.Max(0, Math.Min(y + height, r.Bottom) - Math.Max(y, r.Y));
            }
        return best;
    }
}
