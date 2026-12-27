using WINscreenShot.Core.Annotations;

namespace WINscreenShot.Core.Ocr;

/// <summary>Completa uma leitura com as palavras que outra encontrou onde a primeira não viu nada.</summary>
public static class OcrMerge
{
    private const double SameSpot = 0.3, SameRow = 0.6, SameSize = 1.6, WordGap = 1.5, MuchMore = 1.15, Speck = 0.4;
    /// <summary>Altura, em pixels, a partir da qual uma letra a mais já basta para trocar o trecho.</summary>
    private const double Large = 40;

    /// <param name="main">Leitura preferida.</param>
    /// <param name="replace">Troca o trecho da principal quando a outra leu bem mais letras no mesmo lugar.</param>
    public static OcrResult Complete(OcrResult main, OcrResult extra, bool replace = false)
    {
        var lines = main.Lines.Select(l => l.Words.ToList()).ToList();
        foreach (var line in extra.Lines)
        {
            var known = lines.SelectMany(l => l).Where(k => line.Words.Any(w => Covers(k.Bounds, w.Bounds))).ToList();
            if (replace && known.Count > 0 && Size(line.Words) > Size(known) * (line.Bounds.Height >= Large ? 1 : MuchMore))
            {
                foreach (var l in lines) l.RemoveAll(known.Contains);
                lines.RemoveAll(l => l.Count == 0);
                // As caixas da leitura principal são mais justas na altura.
                var tall = known.MaxBy(k => k.Bounds.Height)!.Bounds;
                bool similar = tall.Height > line.Bounds.Height * 0.6 && tall.Height < line.Bounds.Height * SameSize;
                lines.Add([.. line.Words.Select(w => similar ? w with { Bounds = new(w.Bounds.Left, tall.Top, w.Bounds.Right, tall.Bottom) } : w)]);
                continue;
            }
            var missing = line.Words.Where(w => w.Text.Any(char.IsLetterOrDigit) && !lines.Any(l => l.Any(k => Covers(k.Bounds, w.Bounds)))).ToList();
            if (Size(missing) < 2) continue; // uma letra solta em uma foto quase sempre é engano
            if (missing.Count == line.Words.Count(w => w.Text.Any(char.IsLetterOrDigit)))
                Place(lines, [.. line.Words]);
            else
                foreach (var word in missing) Place(lines, [word]);
        }
        // Uma letra sozinha, ou minúscula perto das vizinhas, costuma ser um risco da foto; e não há o que traduzir nela.
        if (replace)
        {
            foreach (var l in lines)
            {
                double tallest = l.Count == 0 ? 0 : l.Max(w => w.Bounds.Height);
                l.RemoveAll(w => Size([w]) == 1 && w.Bounds.Height < tallest * Speck);
            }
            lines.RemoveAll(l => Size(l) < 2);
        }
        return new([.. lines.Select(l => new OcrLine([.. l.OrderBy(w => w.Bounds.Left)]))]);
    }

    /// <summary>Encaixa na linha que já existe na mesma altura, ou abre uma nova.</summary>
    private static void Place(List<List<OcrWord>> lines, List<OcrWord> words)
    {
        var b = new OcrLine(words).Bounds;
        foreach (var line in lines)
        {
            var row = new OcrLine(line).Bounds;
            double height = Math.Min(row.Height, b.Height), shared = Math.Min(row.Bottom, b.Bottom) - Math.Max(row.Top, b.Top);
            double gap = Math.Max(0, line.Min(k => Math.Max(k.Bounds.Left - b.Right, b.Left - k.Bounds.Right)));
            if (shared < height * SameRow || Math.Max(row.Height, b.Height) > height * SameSize || gap > height * WordGap) continue;
            // A linha existente tem a altura mais justa.
            line.AddRange(words.Select(w => w with { Bounds = new(w.Bounds.Left, row.Top, w.Bounds.Right, row.Bottom) }));
            return;
        }
        lines.Add(words);
    }

    private static int Size(IEnumerable<OcrWord> words) => words.Sum(w => w.Text.Count(char.IsLetterOrDigit));

    private static bool Covers(RectD a, RectD b)
    {
        double w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return w > 0 && h > 0 && w * h > SameSpot * Math.Min(a.Width * a.Height, b.Width * b.Height);
    }
}
