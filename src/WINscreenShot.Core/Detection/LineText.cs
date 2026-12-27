using System.Text;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.Core.Detection;

/// <summary>Texto de uma linha do OCR, com o caminho de volta de cada caractere para a imagem.</summary>
internal sealed class LineText
{
    private readonly IReadOnlyList<OcrWord> _words;
    private readonly int[] _starts;

    public LineText(OcrLine line)
    {
        _words = line.Words;
        _starts = new int[_words.Count];
        var text = new StringBuilder();
        for (int i = 0; i < _words.Count; i++)
        {
            if (i > 0) text.Append(' ');
            _starts[i] = text.Length;
            text.Append(_words[i].Text);
        }
        Text = text.ToString();
    }

    public string Text { get; }

    /// <summary>Retângulo de um trecho. Em parte de uma palavra a posição é estimada, com folga para não deixar sobras.</summary>
    public RectD BoundsOf(int start, int length)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        for (int i = 0; i < _words.Count; i++)
        {
            string word = _words[i].Text;
            int from = Math.Max(0, start - _starts[i]), to = Math.Min(word.Length, start + length - _starts[i]);
            if (from >= to) continue;
            var b = _words[i].Bounds;
            // Não se sabe se a fonte é proporcional ou de largura fixa: vale a estimativa que cobre mais.
            double unit = b.Width / Width(word), fixedUnit = b.Width / word.Length, slack = unit * 0.6;
            if (from > 0) left = Math.Min(left, Math.Max(b.Left, b.Left + Math.Min(Width(word[..from]) * unit, from * fixedUnit) - slack));
            else left = Math.Min(left, b.Left);
            if (to < word.Length) right = Math.Max(right, Math.Min(b.Right, b.Left + Math.Max(Width(word[..to]) * unit, to * fixedUnit) + slack));
            else right = Math.Max(right, b.Right);
            top = Math.Min(top, b.Top);
            bottom = Math.Max(bottom, b.Bottom);
        }
        return new(left, top, right, bottom);
    }

    /// <summary>Larguras relativas típicas de fontes proporcionais.</summary>
    private static double Width(string s) => s.Sum(c => c switch
    {
        'i' or 'l' or 'j' or 'I' or '.' or ',' or ':' or ';' or '|' or '!' or '\'' => 0.5,
        'f' or 't' or 'r' or '-' or '(' or ')' or '/' or '\\' => 0.7,
        'm' or 'w' or 'M' or 'W' or '@' => 1.6,
        >= 'A' and <= 'Z' => 1.2,
        _ => 1,
    });
}
