namespace WINscreenShot.Core.Annotations;

/// <summary>Ponto em pixels físicos da área virtual, com fração.</summary>
public readonly record struct PointD(double X, double Y)
{
    public PointD Offset(double dx, double dy) => new(X + dx, Y + dy);

    public double DistanceTo(PointD o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));

    public double DistanceToSegment(PointD a, PointD b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
        double t = length == 0 ? 0 : Math.Clamp(((X - a.X) * dx + (Y - a.Y) * dy) / length, 0, 1);
        return DistanceTo(new(a.X + t * dx, a.Y + t * dy));
    }
}

public readonly record struct RectD(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public PointD Center => new((Left + Right) / 2, (Top + Bottom) / 2);

    public static RectD FromPoints(PointD a, PointD b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    public RectD Inflate(double d) => new(Left - d, Top - d, Right + d, Bottom + d);
    public bool Contains(PointD p) => p.X >= Left && p.X <= Right && p.Y >= Top && p.Y <= Bottom;
}

public enum ToolKind { Arrow, Line, Rectangle, Ellipse, Pen, Highlighter, Text, Step, Blur, Mosaic, Bar, Eraser, Translation, ObjectEraser }

public static class ToolKinds
{
    /// <summary>Ferramentas que substituem os pixels da captura em vez de desenhar por cima.</summary>
    public static bool IsRedaction(this ToolKind kind) => kind is ToolKind.Blur or ToolKind.Mosaic or ToolKind.Bar or ToolKind.Eraser;
}

/// <param name="Color">0xRRGGBB</param>
/// <param name="Size">Espessura do traço, tamanho da fonte, diâmetro ou intensidade do efeito, em unidades a 100%.</param>
/// <param name="Brush">Cobrir com pincel em vez de retângulo.</param>
public sealed record ToolStyle(int Color, double Size, bool Fill = false, bool Brush = false, double BrushSize = ToolStyle.DefaultBrush)
{
    public const double DefaultBrush = 32, MinBrush = 8, MaxBrush = 120;

    public static readonly IReadOnlyList<int> Palette =
        [0xE81224, 0xF7630C, 0xFFC83D, 0x16A34A, 0x0078D4, 0x8E44AD, 0x000000, 0xFFFFFF];

    public static ToolStyle DefaultFor(ToolKind kind) => kind switch
    {
        ToolKind.Highlighter => new(0xFFC83D, 20),
        ToolKind.Text => new(0xE81224, 24),
        ToolKind.Step => new(0xE81224, 32),
        ToolKind.Blur => new(0, 12),
        ToolKind.Mosaic => new(0, 14),
        ToolKind.Bar or ToolKind.Eraser or ToolKind.Translation => new(0, 1),
        _ => new(0xE81224, 4),
    };

    public static (double Min, double Max) SizeRange(ToolKind kind) => kind switch
    {
        ToolKind.Highlighter => (8, 60),
        ToolKind.Text => (10, 120),
        ToolKind.Step => (18, 96),
        ToolKind.Blur => (3, 40),
        ToolKind.Mosaic => (4, 60),
        ToolKind.Bar or ToolKind.Eraser or ToolKind.Translation => (1, 1),
        _ => (1, 30),
    };

    public static bool SupportsFill(ToolKind kind) => kind is ToolKind.Rectangle or ToolKind.Ellipse or ToolKind.Text;

    public static bool SupportsColor(ToolKind kind) => kind == ToolKind.Bar || !kind.IsRedaction();
    public static bool SupportsSize(ToolKind kind) => kind is not (ToolKind.Bar or ToolKind.Eraser or ToolKind.Translation);

    /// <summary>Preto ou branco, o que tiver mais contraste sobre a cor.</summary>
    public int ContrastColor => ((Color >> 16 & 255) * 299 + (Color >> 8 & 255) * 587 + (Color & 255) * 114) / 1000 >= 150 ? 0 : 0xFFFFFF;

    /// <summary>Corrige valores inválidos vindos do arquivo de configuração.</summary>
    public ToolStyle Sanitize(ToolKind kind)
    {
        var (min, max) = SizeRange(kind);
        return new(Color & 0xFFFFFF, double.IsFinite(Size) ? Math.Clamp(Size, min, max) : DefaultFor(kind).Size, Fill && SupportsFill(kind),
            Brush && kind.IsRedaction(), double.IsFinite(BrushSize) ? Math.Clamp(BrushSize, MinBrush, MaxBrush) : DefaultBrush);
    }
}
