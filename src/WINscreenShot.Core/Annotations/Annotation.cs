using System.Collections.Immutable;
using WINscreenShot.Core.Detection;

namespace WINscreenShot.Core.Annotations;

/// <summary>Objeto imutável em coordenadas da tela. Cada edição gera uma nova instância com o mesmo Id.</summary>
/// <param name="Scale">Escala do monitor onde foi criado; mantém o tamanho aparente igual em qualquer DPI.</param>
public abstract record Annotation(Guid Id, ToolKind Kind, ToolStyle Style, double Scale)
{
    /// <summary>Categoria do dado que esta área oculta, quando ela veio da detecção.</summary>
    public SensitiveKind? Source { get; init; }

    /// <summary>Tamanho em pixels físicos.</summary>
    public double PixelSize => Style.Size * Scale;

    public abstract RectD Bounds { get; }
    public virtual bool IsMeaningful => true;
    public virtual IReadOnlyList<PointD> Handles => BoxHandles(Bounds);

    public abstract bool HitTest(PointD p, double tolerance);
    public abstract Annotation Move(double dx, double dy);

    /// <param name="constrain">Mantém proporções ou ângulos de 45 graus.</param>
    public abstract Annotation Resize(int handle, PointD p, bool constrain);

    /// <summary>Sentido horário a partir do canto superior esquerdo: cantos nos índices pares, meios nos ímpares.</summary>
    protected static IReadOnlyList<PointD> BoxHandles(RectD b) =>
    [
        new(b.Left, b.Top), new(b.Center.X, b.Top), new(b.Right, b.Top), new(b.Right, b.Center.Y),
        new(b.Right, b.Bottom), new(b.Center.X, b.Bottom), new(b.Left, b.Bottom), new(b.Left, b.Center.Y),
    ];

    protected static IReadOnlyList<PointD> CornerHandles(RectD b) =>
        [new(b.Left, b.Top), new(b.Right, b.Top), new(b.Right, b.Bottom), new(b.Left, b.Bottom)];

    /// <summary>Move as bordas ligadas à alça. As bordas podem se cruzar; quem chama normaliza.</summary>
    protected static RectD DragBox(RectD b, int handle, PointD p, bool constrain)
    {
        bool left = handle is 0 or 6 or 7, right = handle is 2 or 3 or 4;
        bool top = handle is 0 or 1 or 2, bottom = handle is 4 or 5 or 6;
        if (constrain && handle % 2 == 0)
            p = Square(new(left ? b.Right : b.Left, top ? b.Bottom : b.Top), p);
        return new(left ? p.X : b.Left, top ? p.Y : b.Top, right ? p.X : b.Right, bottom ? p.Y : b.Bottom);
    }

    internal static PointD Square(PointD anchor, PointD p)
    {
        double side = Math.Max(Math.Abs(p.X - anchor.X), Math.Abs(p.Y - anchor.Y));
        return new(anchor.X + (p.X < anchor.X ? -side : side), anchor.Y + (p.Y < anchor.Y ? -side : side));
    }

    internal static PointD Snap45(PointD anchor, PointD p)
    {
        double step = Math.PI / 4, length = anchor.DistanceTo(p);
        double angle = Math.Round(Math.Atan2(p.Y - anchor.Y, p.X - anchor.X) / step) * step;
        return new(anchor.X + length * Math.Cos(angle), anchor.Y + length * Math.Sin(angle));
    }
}

/// <summary>Seta e linha.</summary>
public sealed record LineAnnotation(Guid Id, ToolKind Kind, ToolStyle Style, double Scale, PointD Start, PointD End)
    : Annotation(Id, Kind, Style, Scale)
{
    public override RectD Bounds => RectD.FromPoints(Start, End);
    public override bool IsMeaningful => Start.DistanceTo(End) >= 3 * Scale;
    public override IReadOnlyList<PointD> Handles => [Start, End];
    public override bool HitTest(PointD p, double tolerance) => p.DistanceToSegment(Start, End) <= PixelSize / 2 + tolerance;
    public override Annotation Move(double dx, double dy) => this with { Start = Start.Offset(dx, dy), End = End.Offset(dx, dy) };

    public override Annotation Resize(int handle, PointD p, bool constrain) => handle == 0
        ? this with { Start = constrain ? Snap45(End, p) : p }
        : this with { End = constrain ? Snap45(Start, p) : p };
}

/// <summary>Retângulo, elipse e áreas ocultadas.</summary>
public sealed record BoxAnnotation(Guid Id, ToolKind Kind, ToolStyle Style, double Scale, RectD Box)
    : Annotation(Id, Kind, Style, Scale)
{
    public override RectD Bounds => Box;
    public override bool IsMeaningful => Math.Max(Box.Width, Box.Height) >= 3 * Scale;

    public override bool HitTest(PointD p, double tolerance)
    {
        if (Kind.IsRedaction()) return Box.Inflate(tolerance).Contains(p);
        double reach = PixelSize / 2 + tolerance;
        if (!Box.Inflate(reach).Contains(p)) return false;
        if (Kind == ToolKind.Rectangle)
            return Style.Fill || Box.Width <= 2 * reach || Box.Height <= 2 * reach || !Box.Inflate(-reach).Contains(p);

        double a = Math.Max(Box.Width / 2, 0.5), b = Math.Max(Box.Height / 2, 0.5);
        double d = (Math.Sqrt(Math.Pow((p.X - Box.Center.X) / a, 2) + Math.Pow((p.Y - Box.Center.Y) / b, 2)) - 1) * Math.Min(a, b);
        return Style.Fill ? d <= reach : Math.Abs(d) <= reach;
    }

    public override Annotation Move(double dx, double dy) =>
        this with { Box = new(Box.Left + dx, Box.Top + dy, Box.Right + dx, Box.Bottom + dy) };

    public override Annotation Resize(int handle, PointD p, bool constrain)
    {
        var r = DragBox(Box, handle, p, constrain);
        return this with { Box = RectD.FromPoints(new(r.Left, r.Top), new(r.Right, r.Bottom)) };
    }
}

/// <summary>Caneta livre, marca-texto e áreas ocultadas com pincel.</summary>
public sealed record StrokeAnnotation(Guid Id, ToolKind Kind, ToolStyle Style, double Scale, ImmutableList<PointD> Points)
    : Annotation(Id, Kind, Style, Scale)
{
    private RectD? _bounds;

    /// <summary>Largura do traço em pixels físicos.</summary>
    public double Thickness => Kind.IsRedaction() ? Style.BrushSize * Scale : PixelSize;

    // O record copia campos privados; as cópias que mudam os pontos precisam recalcular.
    private StrokeAnnotation(StrokeAnnotation original) : base(original) => Points = original.Points;

    public override RectD Bounds => _bounds ??= new(Points.Min(p => p.X), Points.Min(p => p.Y), Points.Max(p => p.X), Points.Max(p => p.Y));

    public override bool HitTest(PointD p, double tolerance)
    {
        double reach = Thickness / 2 + tolerance;
        if (!Bounds.Inflate(reach).Contains(p)) return false;
        var previous = Points[0];
        foreach (var next in Points)
        {
            if (p.DistanceToSegment(previous, next) <= reach) return true;
            previous = next;
        }
        return false;
    }

    public override Annotation Move(double dx, double dy) => this with { Points = [.. Points.Select(p => p.Offset(dx, dy))] };

    public override Annotation Resize(int handle, PointD p, bool constrain)
    {
        var from = Bounds;
        var to = DragBox(from, handle, p, constrain);
        double sx = from.Width < 1 ? 1 : to.Width / from.Width, sy = from.Height < 1 ? 1 : to.Height / from.Height;
        return this with { Points = [.. Points.Select(q => new PointD(to.Left + (q.X - from.Left) * sx, to.Top + (q.Y - from.Top) * sy))] };
    }
}

public delegate (double Width, double Height) TextMeasurer(string text, double pixelSize);

public sealed record TextAnnotation(Guid Id, ToolStyle Style, double Scale, PointD Position, string Text, double Width, double Height)
    : Annotation(Id, ToolKind.Text, Style, Scale)
{
    /// <summary>Folga em volta do texto, usada pelo fundo quando há preenchimento.</summary>
    public static double PaddingFor(double pixelSize) => Math.Round(pixelSize * 0.25);

    public override RectD Bounds => new(Position.X, Position.Y, Position.X + Width, Position.Y + Height);
    public override bool IsMeaningful => !string.IsNullOrWhiteSpace(Text);
    public override IReadOnlyList<PointD> Handles => CornerHandles(Bounds);
    public override bool HitTest(PointD p, double tolerance) => Bounds.Inflate(tolerance).Contains(p);
    public override Annotation Move(double dx, double dy) => this with { Position = Position.Offset(dx, dy) };

    public TextAnnotation Measure(TextMeasurer measure)
    {
        var (w, h) = measure(Text, PixelSize);
        double padding = 2 * PaddingFor(PixelSize);
        return this with { Width = w + padding, Height = h + padding };
    }

    /// <summary>Muda o tamanho da fonte mantendo fixo o canto oposto. O tamanho exato é medido ao concluir.</summary>
    public override Annotation Resize(int handle, PointD p, bool constrain)
    {
        bool left = handle is 0 or 3, top = handle is 0 or 1;
        double wanted = Math.Max(left ? Bounds.Right - p.X : p.X - Bounds.Left, 1) / Math.Max(Width, 1);
        var (min, max) = ToolStyle.SizeRange(ToolKind.Text);
        double size = Math.Clamp(Style.Size * wanted, min, max), k = size / Style.Size;
        double w = Width * k, h = Height * k;
        return this with
        {
            Style = Style with { Size = size },
            Width = w,
            Height = h,
            Position = new(left ? Bounds.Right - w : Position.X, top ? Bounds.Bottom - h : Position.Y),
        };
    }
}

/// <summary>O número não é guardado: vem da ordem entre os passos, então apagar um renumera os demais.</summary>
public sealed record StepAnnotation(Guid Id, ToolStyle Style, double Scale, PointD Center)
    : Annotation(Id, ToolKind.Step, Style, Scale)
{
    private double Radius => PixelSize / 2;
    public override RectD Bounds => new(Center.X - Radius, Center.Y - Radius, Center.X + Radius, Center.Y + Radius);
    public override IReadOnlyList<PointD> Handles => CornerHandles(Bounds);
    public override bool HitTest(PointD p, double tolerance) => p.DistanceTo(Center) <= Radius + tolerance;
    public override Annotation Move(double dx, double dy) => this with { Center = Center.Offset(dx, dy) };

    public override Annotation Resize(int handle, PointD p, bool constrain)
    {
        var (min, max) = ToolStyle.SizeRange(ToolKind.Step);
        double half = Math.Max(Math.Abs(p.X - Center.X), Math.Abs(p.Y - Center.Y));
        return this with { Style = Style with { Size = Math.Clamp(half * 2 / Scale, min, max) } };
    }
}
