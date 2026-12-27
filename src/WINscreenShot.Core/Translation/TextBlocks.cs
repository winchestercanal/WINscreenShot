using System.Text;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.Core.Translation;

/// <summary>Um parágrafo da imagem.</summary>
/// <param name="Text">O que será traduzido: a leitura ou a correção do usuário. Vazio deixa o parágrafo como está na imagem.</param>
public sealed record TextBlock(string Text, IReadOnlyList<OcrLine> Lines)
{
    /// <summary>O que o OCR leu.</summary>
    public string Read { get; init; } = Text;

    public RectD Bounds { get; } = new(Lines.Min(l => l.Bounds.Left), Lines.Min(l => l.Bounds.Top), Lines.Max(l => l.Bounds.Right), Lines.Max(l => l.Bounds.Bottom));
}

/// <summary>Junta as linhas do OCR em parágrafos: frases inteiras dão traduções melhores que linhas soltas.</summary>
public static class TextBlocks
{
    /// <summary>Espaço entre palavras, em alturas de linha, que indica outra coluna.</summary>
    private const double ColumnGap = 2.2;
    /// <summary>Espaço vertical máximo entre linhas do mesmo parágrafo, em alturas de linha.</summary>
    private const double LineGap = 0.95;

    private const double TitleGap = 0.6;

    /// <param name="hidden">Áreas ocultadas. Nenhum bloco passa por cima delas, e o que foi lido dentro delas é descartado.</param>
    /// <returns>Blocos na ordem de leitura. Trechos sem letras, como números e símbolos, ficam de fora.</returns>
    public static IReadOnlyList<TextBlock> Group(OcrResult result, IReadOnlyList<RectD>? hidden = null)
    {
        hidden ??= [];
        var lines = result.Lines.SelectMany(l => SplitColumns(l, hidden)).Where(l => l.Bounds.Height > 0).OrderBy(l => l.Bounds.Center.Y).ToList();
        var groups = new List<List<OcrLine>>();
        foreach (var line in lines)
        {
            var group = groups.Where(g => Continues(g, line) && !hidden.Any(h => Overlaps(h, new OcrLine([.. g.SelectMany(l => l.Words), .. line.Words]).Bounds))).MinBy(g => line.Bounds.Top - g[^1].Bounds.Bottom);
            if (group is null) groups.Add([line]);
            else group.Add(line);
        }
        return [.. groups.Select(g => new TextBlock(Join(g), g)).Where(b => b.Text.Count(char.IsLetter) >= 2).OrderBy(b => b.Bounds.Top).ThenBy(b => b.Bounds.Left)];
    }

    private static bool Overlaps(RectD a, RectD b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    private static IEnumerable<OcrLine> SplitColumns(OcrLine line, IReadOnlyList<RectD> hidden)
    {
        line = new([.. line.Words.Where(w => !hidden.Any(h => h.Contains(w.Bounds.Center)))]);
        if (line.Words.Count == 0) yield break;
        double height = line.Bounds.Height;
        var part = new List<OcrWord> { line.Words[0] };
        foreach (var word in line.Words.Skip(1))
        {
            var gap = new RectD(part[^1].Bounds.Right, line.Bounds.Top, word.Bounds.Left, line.Bounds.Bottom);
            if (gap.Width > height * ColumnGap || hidden.Any(h => Overlaps(h, gap)))
            {
                yield return new([.. part]);
                part.Clear();
            }
            part.Add(word);
        }
        yield return new(part);
    }

    private static bool Continues(List<OcrLine> group, OcrLine line)
    {
        RectD last = group[^1].Bounds, next = line.Bounds;
        double height = Math.Min(last.Height, next.Height);
        double gap = next.Top - last.Bottom;
        if (gap < -height * 0.4 || gap > height * LineGap) return false;
        // A altura da caixa muda com as letras da linha ("ace" e "Ágil"), por isso a folga.
        if (Math.Max(last.Height, next.Height) > height * 1.7) return false;
        double left = group.Min(l => l.Bounds.Left), right = group.Max(l => l.Bounds.Right);
        bool aligned = Math.Abs(next.Left - left) < height * 1.2 || Math.Abs(next.Center.X - (left + right) / 2) < height * 0.6;
        if (!aligned || StartsItem(line.Text)) return false;
        // Título em maiúsculas, centralizado: começar com maiúscula não diz nada.
        if (IsTitle(group[^1]) && IsTitle(line) && gap < height * TitleGap && Math.Abs(next.Center.X - last.Center.X) < height * 0.35
            && Math.Min(last.Width, next.Width) > Math.Max(last.Width, next.Width) * 0.5) return true;
        // Linha curta seguida de maiúscula: itens de menu ou fim de parágrafo, não uma frase que quebrou.
        bool shortLine = last.Width < Math.Max(right - left, next.Width) * 0.75 || group.Count == 1 && last.Width < height * 12;
        return !shortLine || !char.IsUpper(FirstLetter(line.Text));
    }

    private static bool IsTitle(OcrLine line) => line.Words.Count >= 2 && line.Text.Count(char.IsLetter) >= 4 && !line.Text.Any(char.IsLower);

    private static char FirstLetter(string s) => s.FirstOrDefault(char.IsLetter);

    private static bool StartsItem(string s) =>
        s[0] is '•' or '·' or '●' or '▪' or '–' or '*' || s.StartsWith("- ") || s.Length > 2 && char.IsDigit(s[0]) && s[s[1] is >= '0' and <= '9' ? 2 : 1] is '.' or ')';

    private static string Join(List<OcrLine> lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            string next = line.Text;
            if (text.Length > 1 && text[^1] == '-' && char.IsLetter(text[^2]) && char.IsLower(next[0])) text.Length--; // palavra partida no fim da linha
            else if (text.Length > 0 && !(IsIdeographic(text[^1]) && IsIdeographic(next[0]))) text.Append(' ');
            text.Append(next);
        }
        return text.ToString();
    }

    private static bool IsIdeographic(char c) => c is >= '\u3000' and <= '\u9FFF' or >= '\uFF00' and <= '\uFFEF';
}
