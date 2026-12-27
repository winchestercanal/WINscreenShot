using System.Runtime.InteropServices;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Imaging;

/// <summary>Cores e traço de um texto da imagem.</summary>
/// <param name="Background">Cor mais comum atrás das letras.</param>
/// <param name="Color">Cor das letras.</param>
/// <param name="Textured">O fundo é foto, brilho ou ilustração, e não uma cor só.</param>
internal sealed record TextInk(int Background, int Color, bool Textured)
{
    private const double FlatShare = 0.6, StrongInk = 0.25, SureInk = 0.5;

    private int Contrast => Math.Max(1, Distance(Color, Background));

    public static TextInk Of(PixelBuffer image, PixelRect area, RectD bounds)
    {
        var (left, top, right, bottom) = Edges(image, area, bounds);
        var inside = Pixels(image, left, top, right, bottom);
        // Só a faixa logo ao redor: mais longe pode estar fora do botão ou da sombra.
        int ring = Math.Max(3, (int)(bounds.Height * 0.12)), gap = 2;
        var around = new List<int>();
        for (int y = Math.Max(0, top - gap - ring); y < Math.Min(image.Height, bottom + gap + ring); y++)
            for (int x = Math.Max(0, left - gap - ring); x < Math.Min(image.Width, right + gap + ring); x++)
                if (y < top - gap || y >= bottom + gap || x < left - gap || x >= right + gap) around.Add(Pixel(image, x, y));
        if (around.Count > 0)
        {
            int common = Median(around.GroupBy(Bin16).MaxBy(g => g.Count())!);
            if (around.Count(p => Distance(p, common) <= 16) < around.Count * FlatShare) return OnTexture(inside, around);
            // Em volta quase não há letra: decide melhor o fundo do que dentro da caixa, onde a letra pode ser a cor mais comum.
            if (inside.Count(p => Distance(p, common) <= 16) > inside.Count / 5) return OnFlat(inside, right - left, common);
        }
        return OnFlat(inside, right - left, Median(inside.GroupBy(Bin16).MaxBy(g => g.Count())!));
    }

    /// <summary>A letra é a cor que mais se afasta do fundo.</summary>
    private static TextInk OnFlat(List<int> pixels, int width, int background)
    {
        int limit = pixels.Select(p => Distance(p, background)).Order().ElementAt(pixels.Count - 1 - pixels.Count / 50) * 7 / 10;
        // No meio de um traço horizontal a cor é pura; nas bordas o ClearType a tinge de vermelho ou azul.
        var pure = Enumerable.Range(0, pixels.Count).Where(i => i % width > 0 && i % width < width - 1 && Strong(i - 1) && Strong(i) && Strong(i + 1)).Select(i => pixels[i]).ToList();
        if (pure.Count < 4) pure = pixels;
        return new(background, Median(pure.OrderByDescending(p => Distance(p, background)).Take(Math.Max(1, pure.Count / 4))), false);

        bool Strong(int i) => Distance(pixels[i], background) > limit;
    }

    /// <summary>Sobre foto, a letra é a cor que aparece dentro da caixa e quase não aparece em volta dela.</summary>
    private static TextInk OnTexture(List<int> inside, List<int> around)
    {
        int background = Median(around);
        var outside = around.GroupBy(Bin32).ToDictionary(g => g.Key, g => g.Count() / (double)around.Count);
        var letters = inside.GroupBy(Bin32).MaxBy(g => (g.Count() / (double)inside.Count - outside.GetValueOrDefault(g.Key)) * Distance(Median(g), background))!;
        return new(background, Median(letters), true);
    }

    /// <summary>Quanto um pixel é letra, de 0 a 1.</summary>
    private double Amount(int pixel) => Math.Clamp(1 - Distance(pixel, Color) / (double)Contrast, 0, 1);

    /// <summary>Altura real das letras, com a fração das linhas suavizadas. A caixa do OCR erra por um ou dois pixels, muito em letra pequena.</summary>
    public double HeightOf(PixelBuffer image, PixelRect area, RectD b)
    {
        var (left, _, right, _) = Edges(image, area, b);
        int center = Math.Clamp((int)b.Center.Y - area.Y, 0, image.Height - 1), reach = (int)Math.Ceiling(b.Height * 0.8);
        double least = Textured ? SureInk : 0.15, height = Row(center);
        for (int step = -1; step <= 1; step += 2)
            for (int y = center + step; y >= 0 && y < image.Height && Math.Abs(y - center) <= reach && Row(y) is var row && row > least; y += step) height += row;
        return height < b.Height * 0.6 || height > b.Height * 1.4 ? b.Height : height;

        double Row(int y)
        {
            double strongest = 0;
            for (int x = left; x < right; x++)
            {
                int p = Pixel(image, x, y);
                strongest = Math.Max(strongest, Textured ? Amount(p) : Math.Min(1, Distance(p, Background) / (double)Contrast));
            }
            return strongest;
        }
    }

    /// <summary>A linha sem a folga lateral da caixa do OCR, que sobre fotos chega a meia letra.</summary>
    public RectD Tight(PixelBuffer image, PixelRect area, RectD b)
    {
        if (!Textured) return b;
        var (left, top, right, bottom) = Edges(image, area, new(b.Left - b.Height * 0.2, b.Top, b.Right + b.Height * 0.2, b.Bottom));
        int first = left, last = right - 1, least = Math.Max(2, (bottom - top) / 10);
        while (first < last && !HasInk(first)) first++;
        while (last > first && !HasInk(last)) last--;
        return last - first < b.Width * 0.5 ? b : b with { Left = first + area.X, Right = last + 1 + area.X };

        bool HasInk(int x) => Enumerable.Range(top, bottom - top).Count(y => Amount(Pixel(image, x, y)) > SureInk) >= least;
    }

    /// <summary>Largura mediana dos traços, em pixels: separa letra normal de negrito.</summary>
    public double StrokeOf(PixelBuffer image, PixelRect area, RectD b)
    {
        var (left, top, right, bottom) = Edges(image, area, b);
        var runs = new List<double>();
        for (int y = top; y < bottom; y++)
        {
            double run = 0, peak = 0;
            for (int x = left; x <= right; x++)
            {
                double amount = x < right ? Math.Clamp(1 - Average(Pixel(image, x, y), Color) / Math.Max(1, Average(Color, Background)), 0, 1) : 0;
                if (amount > StrongInk)
                {
                    run += amount;
                    peak = Math.Max(peak, amount);
                    continue;
                }
                if (peak > SureInk) runs.Add(run);
                run = peak = 0;
            }
        }
        return runs.Count == 0 ? 0 : runs.Order().ElementAt(runs.Count / 2);
    }

    /// <summary>
    /// Como achar as letras para apagar só elas e manter a foto entre elas. Nulo se outras cores do texto,
    /// como um degradê ou contorno, ficariam para trás: aí a caixa inteira precisa ser refeita.
    /// </summary>
    public LetterInk? Letters(PixelBuffer image, PixelRect area, RectD b, double lineHeight)
    {
        if (!Textured) return null;
        int tolerance = Math.Clamp(Contrast * 6 / 10, 20, 140);
        var (left, top, right, bottom) = Edges(image, area, b);
        var inside = Pixels(image, left, top, right, bottom);
        double share = inside.Count(p => Distance(p, Color) <= tolerance) / (double)inside.Count;
        return share is > 0.06 and < 0.7 ? new(Color, tolerance, Math.Max(2, (int)Math.Round(lineHeight * 0.04))) : null;
    }

    private static (int Left, int Top, int Right, int Bottom) Edges(PixelBuffer image, PixelRect area, RectD b)
    {
        int left = Math.Clamp((int)b.Left - area.X, 0, image.Width - 1), top = Math.Clamp((int)b.Top - area.Y, 0, image.Height - 1);
        return (left, top, Math.Clamp((int)Math.Ceiling(b.Right) - area.X, left + 1, image.Width), Math.Clamp((int)Math.Ceiling(b.Bottom) - area.Y, top + 1, image.Height));
    }

    private static List<int> Pixels(PixelBuffer image, int left, int top, int right, int bottom)
    {
        var pixels = new List<int>((right - left) * (bottom - top));
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++) pixels.Add(Pixel(image, x, y));
        return pixels;
    }

    private static int Bin16(int p) => p >> 4 & 0x0F0F0F;
    private static int Bin32(int p) => p >> 5 & 0x070707;

    private static int Median(IEnumerable<int> colors)
    {
        var all = colors.ToList();
        return Channel(16) << 16 | Channel(8) << 8 | Channel(0);
        int Channel(int shift) => all.Select(c => c >> shift & 255).Order().ElementAt(all.Count / 2);
    }

    public static int Distance(int a, int b) => Math.Max(Math.Abs((a >> 16 & 255) - (b >> 16 & 255)), Math.Max(Math.Abs((a >> 8 & 255) - (b >> 8 & 255)), Math.Abs((a & 255) - (b & 255))));

    /// <summary>Média dos canais: o ClearType desloca um canal para cada lado, e juntos eles somam a cobertura certa.</summary>
    private static double Average(int a, int b) => (Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) + Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) + Math.Abs((a & 255) - (b & 255))) / 3.0;

    /// <summary>Brilho de 0 a 255.</summary>
    public static double Light(int c) => 0.299 * (c >> 16 & 255) + 0.587 * (c >> 8 & 255) + 0.114 * (c & 255);

    public static int Pixel(PixelBuffer image, int x, int y) => (int)(MemoryMarshal.Cast<byte, uint>(image.Data.AsSpan())[y * image.Width + x] & 0xFFFFFF);
}
