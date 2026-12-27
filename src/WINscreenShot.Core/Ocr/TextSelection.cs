using System.Text;
using WINscreenShot.Core.Annotations;

namespace WINscreenShot.Core.Ocr;

/// <summary>Seleção de palavras sobre a imagem, na ordem de leitura, como em uma página web.</summary>
public sealed class TextSelection(OcrResult result)
{
    private readonly (OcrWord Word, int Line)[] _words = [.. result.Lines.SelectMany((l, i) => l.Words.Select(w => (w, i)))];
    /// <summary>Tremor do mouse em um clique não é seleção.</summary>
    private const double MinDrag = 3;

    private PointD _start;
    private int _anchor = -1, _focus = -1;

    public OcrResult Result => result;
    public int WordCount => _words.Length;
    public bool HasSelection => _anchor >= 0;

    public IEnumerable<OcrWord> Selected => HasSelection ? _words[Range].Select(w => w.Word) : [];

    /// <summary>Identifica a seleção atual, para saber quando redesenhar.</summary>
    public (int Anchor, int Focus) Span => (_anchor, _focus);

    /// <summary>Um retângulo por linha, cobrindo também os espaços entre as palavras.</summary>
    public IEnumerable<RectD> SelectedAreas => !HasSelection ? [] : _words[Range].GroupBy(w => w.Line, w => w.Word).Select(l => new OcrLine([.. l]).Bounds);

    /// <summary>Só o trecho selecionado, ainda separado em linhas.</summary>
    public OcrResult SelectedResult => !HasSelection ? OcrResult.Empty : new([.. _words[Range].GroupBy(w => w.Line, w => w.Word).Select(l => new OcrLine([.. l]))]);

    private Range Range => Math.Min(_anchor, _focus)..(Math.Max(_anchor, _focus) + 1);

    /// <summary>Texto selecionado, com as quebras de linha da imagem.</summary>
    public string Text
    {
        get
        {
            if (!HasSelection) return "";
            var text = new StringBuilder();
            int line = -1;
            foreach (var (word, l) in _words[Range])
            {
                if (line >= 0) text.Append(l == line ? " " : Environment.NewLine);
                text.Append(word.Text);
                line = l;
            }
            return text.ToString();
        }
    }

    public void Begin(PointD p)
    {
        _start = p;
        Clear();
    }

    public void Extend(PointD p)
    {
        if (_words.Length == 0 || !HasSelection && _start.DistanceTo(p) < MinDrag) return;
        _anchor = Nearest(_start);
        _focus = Nearest(p);
    }

    public void SelectWordAt(PointD p)
    {
        Clear();
        int i = _words.Length == 0 ? -1 : Nearest(p);
        if (i >= 0 && _words[i].Word.Bounds.Inflate(3).Contains(p)) _anchor = _focus = i;
    }

    public void SelectAll()
    {
        if (_words.Length > 0) (_anchor, _focus) = (0, _words.Length - 1);
    }

    public void Clear() => _anchor = _focus = -1;

    /// <summary>Primeiro a linha mais próxima, depois a palavra mais próxima dentro dela.</summary>
    private int Nearest(PointD p)
    {
        int line = Enumerable.Range(0, result.Lines.Count).MinBy(i => Distance(result.Lines[i].Bounds, p));
        return Enumerable.Range(0, _words.Length).Where(i => _words[i].Line == line).MinBy(i => Distance(_words[i].Word.Bounds, p));
    }

    private static double Distance(RectD r, PointD p) =>
        p.DistanceTo(new(Math.Clamp(p.X, r.Left, r.Right), Math.Clamp(p.Y, r.Top, r.Bottom)));
}
