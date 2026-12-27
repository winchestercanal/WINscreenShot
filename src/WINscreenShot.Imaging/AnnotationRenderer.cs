using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Imaging.Redaction;

namespace WINscreenShot.Imaging;

/// <summary>Único desenho das anotações, usado na tela e na exportação: o que se vê é o que se salva.</summary>
public static class AnnotationRenderer
{
    private const double HighlighterOpacity = 0.4;

    public static readonly FontFamily Font = new("Segoe UI");
    private static readonly Typeface TextFace = new(Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly ConditionalWeakTable<StrokeAnnotation, Geometry> Strokes = new();

    public static FontWeight TextWeight => TextFace.Weight;

    /// <summary>Desenha em pixels da área virtual; quem chama aplica a transformação de destino.</summary>
    /// <param name="patches">Áreas ocultadas já calculadas, pelo Id da anotação.</param>
    public static void Draw(DrawingContext dc, IEnumerable<Annotation> annotations, IReadOnlyDictionary<Guid, RedactionPatch> patches)
    {
        int step = 0;
        foreach (var a in annotations)
        {
            switch (a)
            {
                case TranslationAnnotation translation:
                    DrawPatch(dc, translation.Id, patches);
                    TranslationLayout.Draw(dc, translation);
                    break;
                case { } r when r.Kind.IsRedaction(): DrawPatch(dc, r.Id, patches); break;
                case LineAnnotation { Kind: ToolKind.Arrow } arrow: DrawArrow(dc, arrow); break;
                case LineAnnotation line: dc.DrawLine(PenFor(line), ToPoint(line.Start), ToPoint(line.End)); break;
                case BoxAnnotation box: DrawBox(dc, box); break;
                case StrokeAnnotation stroke: DrawStroke(dc, stroke); break;
                case TextAnnotation text: DrawText(dc, text); break;
                case StepAnnotation s: DrawStep(dc, s, ++step); break;
            }
        }
    }

    private static void DrawPatch(DrawingContext dc, Guid id, IReadOnlyDictionary<Guid, RedactionPatch> patches)
    {
        if (patches.TryGetValue(id, out var patch))
            dc.DrawImage(patch.Image, new Rect(patch.Area.X, patch.Area.Y, patch.Area.Width, patch.Area.Height));
    }

    /// <summary>Achata as anotações sobre o recorte. Precisa rodar na thread da interface.</summary>
    public static PixelBuffer Compose(PixelBuffer image, PixelRect area, IReadOnlyCollection<Annotation> annotations, RedactionLayer redactions)
    {
        if (annotations.Count == 0) return image;
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(ImageExporter.ToBitmapSource(image), new Rect(0, 0, image.Width, image.Height));
            dc.PushTransform(new TranslateTransform(-area.X, -area.Y));
            Draw(dc, annotations, redactions.Update(annotations));
        }
        var target = new RenderTargetBitmap(image.Width, image.Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var result = new PixelBuffer(image.Width, image.Height);
        target.CopyPixels(result.Data, result.Stride, 0);
        return result;
    }

    public static (double Width, double Height) MeasureText(string text, double pixelSize)
    {
        var f = Format(text, pixelSize, Brushes.Black);
        return (Math.Ceiling(f.WidthIncludingTrailingWhitespace), Math.Ceiling(f.Height));
    }

    public static SolidColorBrush BrushFor(int rgb, double opacity = 1)
    {
        var brush = new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private static void DrawArrow(DrawingContext dc, LineAnnotation a)
    {
        Point start = ToPoint(a.Start), end = ToPoint(a.End);
        var direction = end - start;
        if (direction.Length < 0.5) return;
        double length = direction.Length;
        direction.Normalize();
        var normal = new Vector(-direction.Y, direction.X);
        double head = Math.Min(a.PixelSize * 3.2 + 8 * a.Scale, length), half = head * 0.42;
        var neck = end - direction * head;
        var brush = BrushFor(a.Style.Color);
        if (length > head) dc.DrawLine(PenFor(a, PenLineCap.Flat), start, neck + direction * head * 0.1);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(end, true, true);
            g.LineTo(neck + normal * half, true, false);
            g.LineTo(neck - normal * half, true, false);
        }
        geometry.Freeze();
        dc.DrawGeometry(brush, null, geometry);
    }

    private static void DrawBox(DrawingContext dc, BoxAnnotation a)
    {
        var rect = new Rect(a.Box.Left, a.Box.Top, a.Box.Width, a.Box.Height);
        var fill = a.Style.Fill ? BrushFor(a.Style.Color) : null;
        var pen = PenFor(a);
        if (a.Kind == ToolKind.Rectangle) dc.DrawRectangle(fill, pen, rect);
        else dc.DrawEllipse(fill, pen, ToPoint(a.Box.Center), rect.Width / 2, rect.Height / 2);
    }

    private static void DrawStroke(DrawingContext dc, StrokeAnnotation a)
    {
        bool highlighter = a.Kind == ToolKind.Highlighter;
        // A opacidade vai no pincel de um traço único: cruzar o próprio traço não o escurece.
        var pen = new Pen(BrushFor(a.Style.Color, highlighter ? HighlighterOpacity : 1), a.PixelSize)
        {
            StartLineCap = highlighter ? PenLineCap.Flat : PenLineCap.Round,
            EndLineCap = highlighter ? PenLineCap.Flat : PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        pen.Freeze();
        if (a.Points.Count == 1)
        {
            dc.DrawEllipse(pen.Brush, null, ToPoint(a.Points[0]), a.PixelSize / 2, a.PixelSize / 2);
            return;
        }
        dc.DrawGeometry(null, pen, Strokes.GetValue(a, BuildStroke));
    }

    /// <summary>Curvas passando pelos pontos médios, para suavizar o tremor do mouse.</summary>
    private static Geometry BuildStroke(StrokeAnnotation a)
    {
        var points = a.Points.Select(ToPoint).ToArray();
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(points[0], false, false);
            for (int i = 1; i < points.Length - 1; i++)
                g.QuadraticBezierTo(points[i], points[i] + (points[i + 1] - points[i]) / 2, true, true);
            g.LineTo(points[^1], true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    private static void DrawText(DrawingContext dc, TextAnnotation a)
    {
        double padding = TextAnnotation.PaddingFor(a.PixelSize);
        if (a.Style.Fill)
            dc.DrawRoundedRectangle(BrushFor(a.Style.Color), null, new Rect(a.Position.X, a.Position.Y, a.Width, a.Height), padding, padding);
        var brush = BrushFor(a.Style.Fill ? a.Style.ContrastColor : a.Style.Color);
        dc.DrawText(Format(a.Text, a.PixelSize, brush), new Point(a.Position.X + padding, a.Position.Y + padding));
    }

    private static void DrawStep(DrawingContext dc, StepAnnotation a, int number)
    {
        double r = a.PixelSize / 2;
        dc.DrawEllipse(BrushFor(a.Style.Color), null, ToPoint(a.Center), r, r);
        var label = number.ToString(CultureInfo.InvariantCulture);
        var text = Format(label, a.PixelSize * (label.Length > 2 ? 0.4 : 0.55), BrushFor(a.Style.ContrastColor));
        dc.DrawText(text, new Point(a.Center.X - text.Width / 2, a.Center.Y - text.Height / 2));
    }

    private static FormattedText Format(string text, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, TextFace, size, brush, 1);

    private static Pen PenFor(Annotation a, PenLineCap cap = PenLineCap.Round)
    {
        var pen = new Pen(BrushFor(a.Style.Color), a.PixelSize) { StartLineCap = PenLineCap.Round, EndLineCap = cap, LineJoin = PenLineJoin.Miter };
        pen.Freeze();
        return pen;
    }

    private static Point ToPoint(PointD p) => new(p.X, p.Y);
}
