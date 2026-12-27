using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.Imaging;

/// <summary>Encaixa cada tradução no lugar do original, com cor e tamanho parecidos.</summary>
public static class TranslationLayout
{
    /// <summary>Proporções da Segoe UI em relação ao tamanho da fonte.</summary>
    private const double CapHeight = 0.72, LowerHeight = 0.52, Descent = 0.21, InkTop = 0.34, InkGap = 0.4;
    private const double MinFontSize = 6, SameSize = 0.12;
    /// <summary>Espessura do traço em relação à altura da maiúscula.</summary>
    private const double SemiBoldStroke = 0.14, BoldStroke = 0.19, MinCapForWeight = 9, CondensedWidth = 0.8, MinSizeForEffects = 10;
    private const double HaloWidth = 0.1, HaloOpacity = 0.7;
    private const int BackgroundTolerance = 14, MinContrast = 70;
    /// <summary>Fonte estreita que vem com o Windows, para títulos de letras apertadas.</summary>
    private static readonly FontFamily Narrow = new("Bahnschrift, Segoe UI");
    private static readonly ConditionalWeakTable<TranslationAnnotation, FormattedText> Fitted = new();

    /// <param name="image">A área com as ocultações já aplicadas: o que está oculto não influencia o resultado.</param>
    /// <param name="scaleAt">Escala do monitor em um ponto.</param>
    /// <returns>Só o que mudou: textos iguais ao original ficam como estão.</returns>
    public static IReadOnlyList<TranslationAnnotation> Build(PixelBuffer image, PixelRect area, IReadOnlyList<TextBlock> blocks, IReadOnlyList<string> texts, Func<PointD, double> scaleAt)
    {
        var result = new List<TranslationAnnotation>();
        foreach (var (block, text) in blocks.Zip(texts))
        {
            if (string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), block.Read, StringComparison.OrdinalIgnoreCase)) continue;
            var ink = TextInk.Of(image, area, block.Bounds);
            List<RectD> lines = [.. block.Lines.Select(l => ink.Tight(image, area, l.Bounds))];
            RectD bounds = new(lines.Min(l => l.Left), block.Bounds.Top, lines.Max(l => l.Right), block.Bounds.Bottom);
            var (box, flow) = block.Lines.Count > 1 ? (bounds, IsCentered(lines) ? TextFlow.Center : TextFlow.Left)
                : ink.Textured ? (Clip(new(bounds.Left - bounds.Height * 0.25, bounds.Top, bounds.Right + bounds.Height * 0.25, bounds.Bottom), area), TextFlow.Center)
                : Widen(image, area, bounds, ink.Background);
            var heights = block.Lines.Select(l => ink.HeightOf(image, area, l.Bounds)).ToList();
            double[] sizes = [.. block.Lines.Zip(heights, FontSizeOf).Order()];
            double size = sizes[sizes.Length / 2];
            var letters = ink.Letters(image, area, bounds, lines[0].Height);
            // Folga para acentos e descidas que a caixa do OCR corta; nunca passa da área capturada.
            double side = letters is null ? 0 : 0.25;
            var cover = block.Lines.Select(l => Clip(new(l.Bounds.Left - 2 - l.Bounds.Height * side, l.Bounds.Top - l.Bounds.Height * 0.14 - 1, l.Bounds.Right + 2 + l.Bounds.Height * side, l.Bounds.Bottom + l.Bounds.Height * 0.14 + 1), area));
            result.Add(new(Guid.NewGuid(), new ToolStyle(Readable(ink), 1), scaleAt(bounds.Center), box, [.. cover], InSameCase(text.Trim(), block), size, flow, block.Lines.Count)
            {
                Look = LookOf(image, area, block, ink, size, lines.Max(l => l.Width)),
                Letters = letters,
            });
        }
        return [.. result.Select(r => r with { MaxFontSize = Common(r.MaxFontSize) })];

        // Itens de um mesmo menu medem um pouco diferente; tamanhos próximos viram um só.
        double Common(double size)
        {
            double[] near = [.. result.Select(r => r.MaxFontSize).Where(s => Math.Abs(s - size) <= size * SameSize).Order()];
            return near[near.Length / 2];
        }
    }

    /// <summary>Sobre foto, uma cor parecida com o fundo sumiria: vale mais ler do que manter a cor.</summary>
    private static int Readable(TextInk ink) => !ink.Textured || TextInk.Distance(ink.Color, ink.Background) >= MinContrast ? ink.Color : TextInk.Light(ink.Background) < 128 ? 0xFFFFFF : 0;

    /// <summary>Títulos em maiúsculas continuam em maiúsculas.</summary>
    private static string InSameCase(string text, TextBlock block)
    {
        string read = string.Concat(block.Lines.Select(l => l.Text));
        return read.Count(char.IsLetter) >= 3 && !read.Any(char.IsLower) ? text.ToUpper(CultureInfo.CurrentUICulture) : text;
    }

    private static TextLook LookOf(PixelBuffer image, PixelRect area, TextBlock block, TextInk ink, double size, double width)
    {
        double cap = size * CapHeight, stroke = block.Lines.Select(l => ink.StrokeOf(image, area, l.Bounds)).Order().ElementAt(block.Lines.Count / 2) / cap;
        bool large = size >= MinSizeForEffects;
        var widest = block.Lines.MaxBy(l => l.Bounds.Width)!;
        double usual = new FormattedText(widest.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, FaceFor(TextLook.Plain), size, Brushes.Black, 1).Width;
        bool condensed = ink.Textured && large && width < usual * CondensedWidth;
        if (condensed) stroke /= CondensedWidth; // letra estreita tem traço mais fino
        int weight = cap < MinCapForWeight || stroke < SemiBoldStroke ? 400 : stroke < BoldStroke ? 600 : 700;
        int? halo = ink.Textured && large ? TextInk.Light(Readable(ink)) < 128 ? 0xFFFFFF : 0 : null;
        return new(weight, condensed, halo);
    }

    private static Typeface FaceFor(TextLook look) => new(look.Condensed ? Narrow : AnnotationRenderer.Font, FontStyles.Normal, FontWeight.FromOpenTypeWeight(look.Weight), look.Condensed ? FontStretches.Condensed : FontStretches.Normal);

    internal static void Draw(DrawingContext dc, TranslationAnnotation a)
    {
        var text = Fitted.GetValue(a, Fit);
        double size = a.MaxFontSize, ink = text.Height - InkGap * FontSize(text, size);
        bool middle = a.Lines == 1 || ink > a.Box.Height || a.Look.Halo is not null && a.Flow == TextFlow.Center;
        double top = middle ? a.Box.Top + (a.Box.Height - ink) / 2 : a.Box.Top;
        var origin = new Point(a.Box.Left, top - InkTop * FontSize(text, size));
        if (a.Look.Halo is { } halo)
        {
            // Contorno contrário à cor da letra: legível em qualquer parte da foto.
            var pen = new Pen(AnnotationRenderer.BrushFor(halo, HaloOpacity), Math.Max(2, FontSize(text, size) * HaloWidth)) { LineJoin = PenLineJoin.Round };
            var shape = Shapes.GetValue(text, t => t.BuildGeometry(new Point()));
            dc.PushTransform(new TranslateTransform(origin.X, origin.Y));
            dc.DrawGeometry(null, pen, shape);
            dc.Pop();
        }
        dc.DrawText(text, origin);
    }

    private static double FontSize(FormattedText text, double fallback) => FontSizes.TryGetValue(text, out var s) ? (double)s : fallback;

    private static readonly ConditionalWeakTable<FormattedText, object> FontSizes = new();
    private static readonly ConditionalWeakTable<FormattedText, Geometry> Shapes = new();

    /// <summary>Maior tamanho em que o texto cabe na caixa, sem passar do original.</summary>
    private static FormattedText Fit(TranslationAnnotation a)
    {
        var face = FaceFor(a.Look);
        double low = Math.Min(MinFontSize, a.MaxFontSize), high = a.MaxFontSize;
        if (Fits(high)) low = high;
        while (high - low > 0.25)
        {
            double middle = (low + high) / 2;
            if (Fits(middle)) low = middle;
            else high = middle;
        }
        var text = Format(low);
        FontSizes.Add(text, low);
        return text;

        bool Fits(double size)
        {
            var f = Format(size);
            // Uma linha sempre cabe na altura: a caixa de "Cancel", sem descidas, é mais baixa que a de "Salvar alterações".
            // Uma palavra maior que a linha seria partida no meio.
            return f.Height - InkGap * size <= Math.Max(a.Box.Height * 1.08, size) && f.MinWidth <= f.MaxTextWidth;
        }

        FormattedText Format(double size) => new(a.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, AnnotationRenderer.BrushFor(a.Style.Color), 1)
        {
            MaxTextWidth = Math.Max(1, a.Box.Width + 2),
            TextAlignment = a.Flow == TextFlow.Center ? TextAlignment.Center : TextAlignment.Left,
        };
    }

    /// <summary>A caixa do OCR acompanha as letras: "ace" é mais baixa que "Ágil".</summary>
    private static double FontSizeOf(Core.Ocr.OcrLine line, double height)
    {
        var text = line.Text;
        bool tall = text.Any(c => char.IsUpper(c) || char.IsDigit(c) || "bdfhklt".Contains(c));
        bool deep = text.Any(c => "gjpqyç,;Q".Contains(c));
        return Math.Max(MinFontSize, height / ((tall ? CapHeight : LowerHeight) + (deep ? Descent : 0)));
    }

    private static bool IsCentered(List<RectD> lines)
    {
        double height = lines[0].Height;
        double centers = Spread(l => l.Center.X), lefts = Spread(l => l.Left);
        return centers < height * 0.5 && lefts > Math.Max(height * 0.15, centers * 1.5);

        double Spread(Func<RectD, double> edge) => lines.Max(edge) - lines.Min(edge);
    }

    /// <summary>Uma linha pode crescer sobre o fundo vazio ao lado, porque a tradução costuma ser mais longa.</summary>
    private static (RectD Box, TextFlow Flow) Widen(PixelBuffer image, PixelRect area, RectD b, int background)
    {
        int top = Math.Clamp((int)b.Top - area.Y, 0, image.Height - 1), bottom = Math.Clamp((int)Math.Ceiling(b.Bottom) - area.Y, top + 1, image.Height);
        int limit = (int)Math.Max(b.Width, b.Height * 6), margin = (int)Math.Ceiling(b.Height * 0.5), start = (int)Math.Ceiling(b.Height * 0.15) + 1;
        int right = Free((int)Math.Ceiling(b.Right) - area.X + start, 1), left = Free((int)b.Left - area.X - start, -1);
        // Espaço parecido dos dois lados e com borda perto: é o texto de um botão.
        if (left < limit && right < limit && Math.Abs(left - right) <= Math.Max(4, b.Height * 0.5) && left > 0)
        {
            double grow = Math.Max(0, Math.Min(left, right) - margin * 0.6);
            return (new(b.Left - grow, b.Top, b.Right + grow, b.Bottom), TextFlow.Center);
        }
        return (b with { Right = b.Right + Math.Max(0, right - margin) }, TextFlow.Left);

        int Free(int x, int step)
        {
            int count = 0;
            for (; count < limit && x >= 0 && x < image.Width; x += step, count++)
                for (int y = top; y < bottom; y++)
                    if (TextInk.Distance(TextInk.Pixel(image, x, y), background) > BackgroundTolerance) return count;
            return count;
        }
    }

    private static RectD Clip(RectD r, PixelRect a) => new(Math.Max(r.Left, a.X), Math.Max(r.Top, a.Y), Math.Min(r.Right, a.Right), Math.Min(r.Bottom, a.Bottom));
}
