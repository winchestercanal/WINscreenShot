namespace WINscreenShot.Core.Geometry;

/// <summary>Ponto em pixels físicos na área de trabalho virtual (pode ser negativo).</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>Retângulo em pixels físicos. Right e Bottom são exclusivos.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public long Area => IsEmpty ? 0 : (long)Width * Height;

    public static PixelRect FromEdges(int left, int top, int right, int bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>Menor retângulo que contém os dois pixels, inclusive.</summary>
    public static PixelRect FromPixels(PixelPoint a, PixelPoint b) =>
        FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);

    public bool Contains(PixelPoint p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public PixelRect Intersect(PixelRect o)
    {
        int l = Math.Max(X, o.X), t = Math.Max(Y, o.Y), r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r <= l || b <= t ? default : FromEdges(l, t, r, b);
    }

    public static PixelRect Union(IEnumerable<PixelRect> rects)
    {
        int l = int.MaxValue, t = int.MaxValue, r = int.MinValue, b = int.MinValue;
        foreach (var x in rects)
        {
            if (x.IsEmpty) continue;
            l = Math.Min(l, x.X); t = Math.Min(t, x.Y); r = Math.Max(r, x.Right); b = Math.Max(b, x.Bottom);
        }
        return r == int.MinValue ? default : FromEdges(l, t, r, b);
    }
}

/// <summary>Coordenadas independentes de DPI, relativas ao canto de um monitor.</summary>
public readonly record struct DipRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <param name="Handle">HMONITOR</param>
/// <param name="Scale">1,0 = 100%; 1,5 = 150%</param>
public sealed record MonitorInfo(nint Handle, string DeviceName, PixelRect Bounds, double Scale, bool IsPrimary)
{
    public DipRect ToDip(PixelRect r) =>
        new((r.X - Bounds.X) / Scale, (r.Y - Bounds.Y) / Scale, r.Width / Scale, r.Height / Scale);

    public (double X, double Y) ToDip(PixelPoint p) => ((p.X - Bounds.X) / Scale, (p.Y - Bounds.Y) / Scale);

    public PixelPoint ToPixel(double dipX, double dipY) =>
        new(Bounds.X + (int)Math.Floor(dipX * Scale + 1e-6), Bounds.Y + (int)Math.Floor(dipY * Scale + 1e-6));
}

public static class MonitorLayout
{
    public static PixelRect VirtualBounds(IEnumerable<MonitorInfo> monitors) =>
        PixelRect.Union(monitors.Select(m => m.Bounds));

    /// <summary>Monitor que contém o ponto ou, se ele cair num vão, o mais próximo.</summary>
    public static MonitorInfo At(IReadOnlyList<MonitorInfo> monitors, PixelPoint p) =>
        monitors.MinBy(m => DistanceSquared(m.Bounds, p)) ?? throw new InvalidOperationException("Nenhum monitor.");

    private static long DistanceSquared(PixelRect r, PixelPoint p)
    {
        long dx = Math.Max(0, Math.Max(r.X - p.X, p.X - (r.Right - 1)));
        long dy = Math.Max(0, Math.Max(r.Y - p.Y, p.Y - (r.Bottom - 1)));
        return dx * dx + dy * dy;
    }
}
