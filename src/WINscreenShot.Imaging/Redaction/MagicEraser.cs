using OpenCvSharp;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Imaging.Redaction;

public enum EraseMethod { Flat, Gradient, Texture }

/// <summary>Cobre uma região com o fundo ao redor. Só lê pixels de fora da região, nunca os que estão sendo apagados.</summary>
public static class MagicEraser
{
    private const int Gap = 1, RingWidth = 4, MaxSamples = 4000, Rounds = 200;
    private const int FlatTolerance = 2, GradientTolerance = 3;
    private const double RequiredShare = 0.6, SecondBackgroundShare = 0.2;
    /// <summary>Acima disto a reconstrução de textura roda em escala reduzida, para não travar a tela.</summary>
    private const int MaxInpaintPixels = 150_000;
    private const double InpaintRadius = 4;

    private readonly record struct Sample(double X, double Y, byte B, byte G, byte R)
    {
        public bool Near(double b, double g, double r, double tolerance) =>
            Math.Abs(B - b) <= tolerance && Math.Abs(G - g) <= tolerance && Math.Abs(R - r) <= tolerance;
    }

    /// <summary>Cor = Base + X * dx + Y * dy, por canal.</summary>
    private readonly record struct Plane(double B0, double Bx, double By, double G0, double Gx, double Gy, double R0, double Rx, double Ry)
    {
        public (double B, double G, double R) At(double x, double y) => (B0 + Bx * x + By * y, G0 + Gx * x + Gy * y, R0 + Rx * x + Ry * y);

        public bool Fits(Sample s)
        {
            var (b, g, r) = At(s.X, s.Y);
            return s.Near(b, g, r, GradientTolerance);
        }
    }

    /// <summary>Margem de contexto que o recorte deve ter em volta da região.</summary>
    public static int MarginFor(PixelRect region) => 16 + Math.Max(region.Width, region.Height) / 10;

    /// <param name="mask">Um byte por pixel da região; zero mantém o original. Nulo apaga a região inteira.</param>
    /// <param name="preview">Durante o arrasto, textura é aproximada por uma cor.</param>
    public static (PixelBuffer Pixels, EraseMethod Method) Erase(PixelBuffer input, PixelRect region, byte[]? mask, bool preview = false)
    {
        using var full = new Mat(input.Height, input.Width, MatType.CV_8UC1, Scalar.All(0));
        using (var inside = new Mat(full, new Rect(region.X, region.Y, region.Width, region.Height)))
        {
            if (mask is null) inside.SetTo(Scalar.All(255));
            else
            {
                using var m = Mat.FromPixelData(region.Height, region.Width, MatType.CV_8UC1, mask);
                m.CopyTo(inside);
            }
        }
        var samples = SampleRing(input, full);
        // Região do tamanho da tela inteira: não há fundo em volta para copiar.
        if (samples.Count == 0) return (PixelEffects.Solid(region.Width, region.Height, 0), EraseMethod.Flat);

        var (color, flatShare) = Dominant(samples);
        var (plane, planeShare) = FitPlane(samples);
        if (planeShare > flatShare + 0.1 && planeShare >= RequiredShare && !HasSecondBackground(samples, s => !plane.Fits(s)))
            return (Fill(region, plane), EraseMethod.Gradient);
        bool flat = flatShare >= RequiredShare && !HasSecondBackground(samples, s => !s.Near(color.B, color.G, color.R, FlatTolerance));
        if (flat || preview)
            return (PixelEffects.Solid(region.Width, region.Height, color.R << 16 | color.G << 8 | color.B), flat ? EraseMethod.Flat : EraseMethod.Texture);
        return (Inpaint(input, full, region), EraseMethod.Texture);
    }

    /// <summary>Pixels de um anel em volta da máscara, pulando o contorno suavizado do que está sendo apagado.</summary>
    private static List<Sample> SampleRing(PixelBuffer input, Mat mask)
    {
        using var inner = new Mat();
        using var outer = new Mat();
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
        Cv2.Dilate(mask, inner, kernel, iterations: Gap);
        Cv2.Dilate(inner, outer, kernel, iterations: RingWidth);
        Cv2.Subtract(outer, inner, outer);
        int count = Cv2.CountNonZero(outer), step = Math.Max(1, count / MaxSamples);
        var samples = new List<Sample>(Math.Min(count, MaxSamples * 2));
        outer.GetArray(out byte[] ring);
        int seen = 0;
        for (int i = 0; i < ring.Length; i++)
            if (ring[i] != 0 && seen++ % step == 0)
                samples.Add(new(i % input.Width, i / input.Width, input.Data[i * 4], input.Data[i * 4 + 1], input.Data[i * 4 + 2]));
        return samples;
    }

    /// <summary>Cor mais comum e a fração das amostras que a seguem.</summary>
    private static ((byte B, byte G, byte R) Color, double Share) Dominant(List<Sample> samples)
    {
        var bin = samples.GroupBy(Bin).MaxBy(g => g.Count())!;
        var seed = (B: Median(bin.Select(s => s.B)), G: Median(bin.Select(s => s.G)), R: Median(bin.Select(s => s.R)));
        var near = samples.Where(s => s.Near(seed.B, seed.G, seed.R, 8)).ToList();
        var color = (B: Median(near.Select(s => s.B)), G: Median(near.Select(s => s.G)), R: Median(near.Select(s => s.R)));
        return (color, samples.Count(s => s.Near(color.B, color.G, color.R, FlatTolerance)) / (double)samples.Count);
    }

    /// <summary>Um segundo grupo grande de mesma cor indica dois fundos, não texto encostado na borda.</summary>
    private static bool HasSecondBackground(List<Sample> samples, Func<Sample, bool> isOutlier) =>
        samples.Where(isOutlier).GroupBy(Bin).Select(g => g.Count()).DefaultIfEmpty().Max() >= samples.Count * SecondBackgroundShare;

    private static int Bin(Sample s) => s.B >> 3 << 10 | s.G >> 3 << 5 | s.R >> 3;

    private static byte Median(IEnumerable<byte> values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    /// <summary>RANSAC: ignora texto e bordas próximas. Semente fixa para o resultado não mudar entre redesenhos.</summary>
    private static (Plane Plane, double Share) FitPlane(List<Sample> samples)
    {
        var random = new Random(1);
        var test = samples.Where((_, i) => i % Math.Max(1, samples.Count / 500) == 0).ToList();
        Plane best = default;
        int bestCount = 0;
        for (int i = 0; i < Rounds; i++)
        {
            Sample[] three = [samples[random.Next(samples.Count)], samples[random.Next(samples.Count)], samples[random.Next(samples.Count)]];
            if (LeastSquares(three) is not { } plane) continue;
            int count = test.Count(plane.Fits);
            if (count > bestCount) (best, bestCount) = (plane, count);
        }
        if (bestCount == 0) return (default, 0);
        if (LeastSquares([.. samples.Where(best.Fits)]) is { } refined) best = refined;
        return (best, samples.Count(best.Fits) / (double)samples.Count);
    }

    private static Plane? LeastSquares(IReadOnlyList<Sample> samples)
    {
        if (samples.Count < 3) return null;
        double mx = samples.Average(s => s.X), my = samples.Average(s => s.Y), xx = 0, xy = 0, yy = 0;
        Span<double> mean = [samples.Average(s => s.B), samples.Average(s => s.G), samples.Average(s => s.R)];
        Span<double> cx = stackalloc double[3], cy = stackalloc double[3];
        cx.Clear();
        cy.Clear();
        foreach (var s in samples)
        {
            double dx = s.X - mx, dy = s.Y - my;
            xx += dx * dx;
            xy += dx * dy;
            yy += dy * dy;
            Span<double> d = [s.B - mean[0], s.G - mean[1], s.R - mean[2]];
            for (int c = 0; c < 3; c++) { cx[c] += dx * d[c]; cy[c] += dy * d[c]; }
        }
        double det = xx * yy - xy * xy;
        if (det < 1e-3 * Math.Max(1, xx * yy)) return null;
        Span<double> p = stackalloc double[9];
        for (int c = 0; c < 3; c++)
        {
            double gx = (cx[c] * yy - cy[c] * xy) / det, gy = (cy[c] * xx - cx[c] * xy) / det;
            (p[c * 3], p[c * 3 + 1], p[c * 3 + 2]) = (mean[c] - gx * mx - gy * my, gx, gy);
        }
        return new(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], p[8]);
    }

    private static PixelBuffer Fill(PixelRect region, Plane plane)
    {
        var result = new PixelBuffer(region.Width, region.Height);
        for (int y = 0, i = 0; y < region.Height; y++)
            for (int x = 0; x < region.Width; x++, i += 4)
            {
                var (b, g, r) = plane.At(region.X + x, region.Y + y);
                (result.Data[i], result.Data[i + 1], result.Data[i + 2], result.Data[i + 3]) = (Clamp(b), Clamp(g), Clamp(r), 255);
            }
        return result;

        static byte Clamp(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
    }

    private static PixelBuffer Inpaint(PixelBuffer input, Mat mask, PixelRect region)
    {
        using var source = PixelEffects.Wrap(input);
        using var bgr = new Mat();
        using var hole = new Mat();
        using var result = new Mat();
        Cv2.CvtColor(source, bgr, ColorConversionCodes.BGRA2BGR);
        // O contorno suavizado também é refeito; senão a cor apagada vaza para dentro.
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Rect, new Size(3, 3));
        Cv2.Dilate(mask, hole, kernel);
        double scale = Math.Sqrt(MaxInpaintPixels / (double)Math.Max(1, Cv2.CountNonZero(hole)));
        if (scale < 1)
        {
            // O conteúdo oculto sai antes de reduzir, para não se misturar com os vizinhos.
            bgr.SetTo(Scalar.All(0), hole);
            Cv2.Resize(bgr, bgr, new Size(0, 0), scale, scale, InterpolationFlags.Area);
            Cv2.Resize(hole, hole, bgr.Size(), 0, 0, InterpolationFlags.Area);
            Cv2.Threshold(hole, hole, 0, 255, ThresholdTypes.Binary);
        }
        Cv2.Inpaint(bgr, hole, result, InpaintRadius, InpaintTypes.Telea);
        if (scale < 1) Cv2.Resize(result, result, new Size(input.Width, input.Height), 0, 0, InterpolationFlags.Linear);
        Cv2.CvtColor(result, result, ColorConversionCodes.BGR2BGRA);
        return PixelEffects.Copy(result, region);
    }
}
