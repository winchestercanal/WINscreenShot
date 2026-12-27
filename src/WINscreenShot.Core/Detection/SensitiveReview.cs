using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.Core.Detection;

/// <summary>Uma categoria presente na captura.</summary>
public sealed record SensitiveCategory(SensitiveKind Kind, int Count, bool IsHidden);

/// <summary>
/// Aplica as detecções como ocultações comuns, que passam pelo mesmo desfazer, desenho e exportação das feitas à mão.
/// </summary>
/// <param name="disabled">Categorias que começam desligadas.</param>
public sealed class SensitiveReview(AnnotationEditor annotations, ToolKind effect, IReadOnlySet<SensitiveKind> disabled)
{
    private readonly Dictionary<SensitiveKind, List<Annotation>> _off = [];
    private readonly List<OcrResult> _texts = [];
    /// <summary>O que o usuário removeu com o X não volta quando chega a leitura do outro motor.</summary>
    private readonly List<RectD> _removed = [];

    private ToolKind _effect = effect;

    /// <summary>Estilo em uso. Vem das próprias áreas para acompanhar o desfazer.</summary>
    public ToolKind Effect => Hidden.LastOrDefault()?.Kind ?? _effect;
    /// <summary>Cor da tarja sólida.</summary>
    public int BarColor => Hidden.LastOrDefault(a => a.Kind == ToolKind.Bar)?.Style.Color ?? annotations.Styles[ToolKind.Bar].Color;
    /// <summary>Retângulo sendo arrastado para acrescentar uma área.</summary>
    public RectD? Draft { get; set; }

    public IEnumerable<Annotation> Hidden => annotations.Visible.Where(a => a.Source is not null);

    public IReadOnlyList<SensitiveCategory> Categories
    {
        get
        {
            var shown = Hidden.GroupBy(a => a.Source!.Value).ToDictionary(g => g.Key, g => g.Count());
            return [.. Enum.GetValues<SensitiveKind>()
                .Select(k => shown.TryGetValue(k, out int n) ? new SensitiveCategory(k, n, true) : new(k, _off.GetValueOrDefault(k)?.Count ?? 0, false))
                .Where(c => c.Count > 0)];
        }
    }

    /// <summary>Descarta o resultado anterior; o que o usuário acrescentou fica.</summary>
    public void Restart()
    {
        _off.Clear();
        _texts.Clear();
        _removed.Clear();
        annotations.Apply(items => items.RemoveAll(a => a.Source is not (null or SensitiveKind.Manual)));
    }

    /// <summary>Acrescenta o resultado de uma leitura. O que uma leitura anterior já achou é ampliado, não duplicado.</summary>
    /// <param name="scaleAt">Escala do monitor em um ponto.</param>
    /// <param name="step">Leituras com a mesma chave viram um único passo do desfazer.</param>
    public void Add(OcrResult text, IEnumerable<Detection> detections, Func<PointD, double> scaleAt, string step)
    {
        _texts.Insert(0, text);
        annotations.Apply(items =>
        {
            foreach (var d in detections)
            {
                var box = Pad(d.Bounds);
                int same = items.FindIndex(a => a.Source is not null && Covers(a.Bounds, box));
                if (same >= 0)
                {
                    if (items[same] is BoxAnnotation old) items = items.SetItem(same, old with { Box = Union(old.Box, box) });
                    continue;
                }
                if (_removed.Exists(r => Covers(r, box)) || _off.Values.Any(l => l.Exists(a => Covers(a.Bounds, box)))) continue;
                var created = Create(box, d.Kind, scaleAt(box.Center));
                bool off = (disabled.Contains(d.Kind) || _off.ContainsKey(d.Kind)) && !items.Exists(a => a.Source == d.Kind);
                if (off) Off(d.Kind).Add(created);
                else items = items.Add(created);
            }
            return items;
        }, step);
    }

    /// <summary>Liga ou desliga uma categoria inteira.</summary>
    public void Toggle(SensitiveKind kind)
    {
        var shown = Hidden.Where(a => a.Source == kind).ToList();
        var effect = Effect;
        if (shown.Count > 0)
        {
            _effect = effect;
            _off[kind] = shown;
            annotations.Apply(items => items.RemoveAll(a => a.Source == kind));
        }
        else if (_off.Remove(kind, out var stored)) annotations.Apply(items => items.AddRange(stored.Select(a => WithEffect(a, effect))));
    }

    /// <summary>Troca o estilo de tudo o que foi detectado.</summary>
    public void SetEffect(ToolKind effect)
    {
        _effect = effect;
        annotations.Apply(items => [.. items.Select(a => a.Source is null ? a : WithEffect(a, effect))]);
    }

    /// <summary>Troca a cor de todas as tarjas da revisão e das próximas.</summary>
    public void SetBarColor(int rgb)
    {
        annotations.SetDefaultStyle(ToolKind.Bar, annotations.Styles[ToolKind.Bar] with { Color = rgb });
        annotations.Apply(items => [.. items.Select(a => a.Source is null || a.Kind != ToolKind.Bar ? a : a with { Style = a.Style with { Color = rgb } })]);
    }

    public void Remove(Guid id)
    {
        if (Hidden.FirstOrDefault(a => a.Id == id) is not { } item) return;
        _removed.Add(item.Bounds);
        annotations.Apply(items => items.Remove(item));
    }

    public void AddArea(RectD area, double scale) => annotations.Apply(items => items.Add(Create(area, SensitiveKind.Manual, scale)));

    /// <summary>Oculta a palavra sob o ponto, se houver uma ainda visível.</summary>
    public void AddWordAt(PointD p, double scale)
    {
        if (Hidden.Any(a => a.Bounds.Contains(p))) return;
        var word = _texts.SelectMany(t => t.Lines).SelectMany(l => l.Words).FirstOrDefault(w => w.Bounds.Inflate(2).Contains(p));
        if (word is not null) AddArea(Pad(word.Bounds), scale);
    }

    private List<Annotation> Off(SensitiveKind kind) => _off.TryGetValue(kind, out var l) ? l : _off[kind] = [];

    private BoxAnnotation Create(RectD box, SensitiveKind kind, double scale) =>
        new(Guid.NewGuid(), Effect, StyleOf(Effect), scale, box) { Source = kind };

    private Annotation WithEffect(Annotation a, ToolKind kind) => a with { Kind = kind, Style = StyleOf(kind) };

    private ToolStyle StyleOf(ToolKind kind) => annotations.Styles[kind] with { Brush = false };

    /// <summary>As caixas do OCR são justas; a folga cobre as bordas suavizadas das letras.</summary>
    private static RectD Pad(RectD b)
    {
        double d = Math.Max(2, b.Height * 0.12);
        return new(Math.Floor(b.Left - d), Math.Floor(b.Top - d), Math.Ceiling(b.Right + d), Math.Ceiling(b.Bottom + d));
    }

    /// <summary>Verdadeiro se os retângulos são o mesmo dado: um cobre boa parte do outro.</summary>
    private static bool Covers(RectD a, RectD b)
    {
        double w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return w > 0 && h >= 0.6 * Math.Min(a.Height, b.Height) && w * h >= 0.5 * Math.Min(a.Width * a.Height, b.Width * b.Height);
    }

    private static RectD Union(RectD a, RectD b) =>
        new(Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));
}
