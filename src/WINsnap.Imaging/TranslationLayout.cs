using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using WINsnap.Core.Annotations;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Translation;

namespace WINsnap.Imaging;

/// <summary>Encaixa cada tradução no lugar do original, com cor e tamanho parecidos.</summary>
public static class TranslationLayout
{
    /// <summary>Proporções da Segoe UI em relação ao tamanho da fonte.</summary>
    private const double CapHeight = 0.72, LowerHeight = 0.52, Descent = 0.21, InkTop = 0.34, InkGap = 0.4;
    private const double MinFontSize = 6, SameSize = 0.12;
    private const int BackgroundTolerance = 14;
    private static readonly Typeface Face = new(AnnotationRenderer.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly ConditionalWeakTable<TranslationAnnotation, FormattedText> Fitted = new();

    /// <param name="image">A área com as ocultações já aplicadas: o que está oculto não influencia o resultado.</param>
    /// <param name="scaleAt">Escala do monitor em um ponto.</param>
    /// <returns>Só o que mudou: textos iguais ao original ficam como estão.</returns>
    public static IReadOnlyList<TranslationAnnotation> Build(PixelBuffer image, PixelRect area, IReadOnlyList<TextBlock> blocks, IReadOnlyList<string> texts, Func<PointD, double> scaleAt)
    {
        var result = new List<TranslationAnnotation>();
        foreach (var (block, text) in blocks.Zip(texts))
        {
            if (string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), block.Text, StringComparison.OrdinalIgnoreCase)) continue;
            var bounds = block.Bounds;
            var (background, ink) = Colors(image, area, bounds);
            var (box, flow) = block.Lines.Count == 1 ? Widen(image, area, bounds, background) : (bounds, IsCentered(block) ? TextFlow.Center : TextFlow.Left);
            double[] sizes = [.. block.Lines.Select(l => FontSizeOf(l, InkHeight(image, area, l.Bounds, background, ink))).Order()];
            // Folga para acentos e descidas que a caixa do OCR corta; nunca passa da área capturada.
            var cover = block.Lines.Select(l => Clip(new(l.Bounds.Left - 2, l.Bounds.Top - l.Bounds.Height * 0.14 - 1, l.Bounds.Right + 2, l.Bounds.Bottom + l.Bounds.Height * 0.14 + 1), area));
            result.Add(new(Guid.NewGuid(), new ToolStyle(ink, 1), scaleAt(bounds.Center), box, [.. cover], text.Trim(), sizes[sizes.Length / 2], flow, block.Lines.Count));
        }
        return [.. result.Select(r => r with { MaxFontSize = Common(r.MaxFontSize) })];

        // Itens de um mesmo menu medem um pouco diferente; tamanhos próximos viram um só.
        double Common(double size)
        {
            double[] near = [.. result.Select(r => r.MaxFontSize).Where(s => Math.Abs(s - size) <= size * SameSize).Order()];
            return near[near.Length / 2];
        }
    }

    internal static void Draw(DrawingContext dc, TranslationAnnotation a)
    {
        var text = Fitted.GetValue(a, Fit);
        double size = a.MaxFontSize, ink = text.Height - InkGap * FontSize(text, size);
        double top = a.Lines == 1 || ink > a.Box.Height ? a.Box.Top + (a.Box.Height - ink) / 2 : a.Box.Top;
        dc.DrawText(text, new Point(a.Box.Left, top - InkTop * FontSize(text, size)));
    }

    private static double FontSize(FormattedText text, double fallback) => FontSizes.TryGetValue(text, out var s) ? (double)s : fallback;

    private static readonly ConditionalWeakTable<FormattedText, object> FontSizes = new();

    /// <summary>Maior tamanho em que o texto cabe na caixa, sem passar do original.</summary>
    private static FormattedText Fit(TranslationAnnotation a)
    {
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

        FormattedText Format(double size) => new(a.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Face, size, AnnotationRenderer.BrushFor(a.Style.Color), 1)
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

    /// <summary>Altura real das letras, com a fração das linhas suavizadas. A caixa do OCR erra por um ou dois pixels, muito em letra pequena.</summary>
    private static double InkHeight(PixelBuffer image, PixelRect area, RectD b, int background, int ink)
    {
        int left = Math.Clamp((int)b.Left - area.X, 0, image.Width - 1), right = Math.Clamp((int)Math.Ceiling(b.Right) - area.X, left + 1, image.Width);
        int center = Math.Clamp((int)b.Center.Y - area.Y, 0, image.Height - 1), reach = (int)Math.Ceiling(b.Height * 0.8);
        double contrast = Math.Max(1, Distance(ink, background)), height = Row(center);
        for (int step = -1; step <= 1; step += 2)
            for (int y = center + step; y >= 0 && y < image.Height && Math.Abs(y - center) <= reach && Row(y) is > 0.15 and var row; y += step) height += row;
        return height < b.Height * 0.6 || height > b.Height * 1.4 ? b.Height : height;

        double Row(int y)
        {
            int strongest = 0;
            for (int x = left; x < right; x++) strongest = Math.Max(strongest, Distance(Pixel(image, x, y), background));
            return Math.Min(1, strongest / contrast);
        }
    }

    private static bool IsCentered(TextBlock block)
    {
        double height = block.Lines[0].Bounds.Height, center = block.Bounds.Center.X;
        return block.Lines.All(l => Math.Abs(l.Bounds.Center.X - center) < height * 0.5) && block.Lines.Any(l => l.Bounds.Left - block.Bounds.Left > height);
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
                    if (Distance(Pixel(image, x, y), background) > BackgroundTolerance) return count;
            return count;
        }
    }

    /// <summary>Fundo é a cor mais comum; a letra é a que mais se afasta dele.</summary>
    private static (int Background, int Ink) Colors(PixelBuffer image, PixelRect area, RectD b)
    {
        int left = Math.Clamp((int)b.Left - area.X, 0, image.Width - 1), right = Math.Clamp((int)Math.Ceiling(b.Right) - area.X, left + 1, image.Width);
        int top = Math.Clamp((int)b.Top - area.Y, 0, image.Height - 1), bottom = Math.Clamp((int)Math.Ceiling(b.Bottom) - area.Y, top + 1, image.Height);
        var pixels = new List<int>((right - left) * (bottom - top));
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++) pixels.Add(Pixel(image, x, y));
        int background = Median(pixels.GroupBy(p => p >> 4 & 0x0F0F0F).MaxBy(g => g.Count())!);
        int width = right - left, limit = pixels.Select(p => Distance(p, background)).Order().ElementAt(pixels.Count - 1 - pixels.Count / 50) * 7 / 10;
        // No meio de um traço horizontal a cor é pura; nas bordas o ClearType a tinge de vermelho ou azul.
        var pure = Enumerable.Range(0, pixels.Count).Where(i => i % width > 0 && i % width < width - 1 && Strong(i - 1) && Strong(i) && Strong(i + 1)).Select(i => pixels[i]).ToList();
        if (pure.Count < 4) pure = pixels;
        return (background, Median(pure.OrderByDescending(p => Distance(p, background)).Take(Math.Max(1, pure.Count / 4))));

        bool Strong(int i) => Distance(pixels[i], background) > limit;
    }

    private static int Median(IEnumerable<int> colors)
    {
        var all = colors.ToList();
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        int Channel(int shift) => all.Select(c => c >> shift & 255).Order().ElementAt(all.Count / 2);
    }

    private static int Distance(int a, int b) => Math.Max(Math.Abs((a >> 16 & 255) - (b >> 16 & 255)), Math.Max(Math.Abs((a >> 8 & 255) - (b >> 8 & 255)), Math.Abs((a & 255) - (b & 255))));

    private static int Pixel(PixelBuffer image, int x, int y) => (int)(MemoryMarshal.Cast<byte, uint>(image.Data.AsSpan())[y * image.Width + x] & 0xFFFFFF);

    private static RectD Clip(RectD r, PixelRect a) => new(Math.Max(r.Left, a.X), Math.Max(r.Top, a.Y), Math.Min(r.Right, a.Right), Math.Min(r.Bottom, a.Bottom));
}
