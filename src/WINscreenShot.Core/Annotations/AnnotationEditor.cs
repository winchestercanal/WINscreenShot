using System.Collections.Immutable;

namespace WINscreenShot.Core.Annotations;

/// <summary>Texto em digitação. ExistingId aponta para a anotação sendo reeditada.</summary>
public sealed record TextDraft(Guid? ExistingId, PointD Position, ToolStyle Style, double Scale, string Text);

/// <summary>Máquina de estados das ferramentas: desenhar, selecionar, mover, redimensionar e editar.</summary>
public sealed class AnnotationEditor
{
    private enum Operation { None, Draw, Move, Resize, Erase }

    private const double ToleranceDip = 6;

    private readonly AnnotationDocument _document = new();
    private readonly Dictionary<ToolKind, ToolStyle> _styles;
    private readonly TextMeasurer _measure;
    private Operation _operation;
    private Annotation? _original, _draft;
    private PointD _start;
    private int _handle;
    private double _reach;
    /// <summary>Objetos tocados pela borracha neste arrasto; só saem do documento ao soltar.</summary>
    private ImmutableHashSet<Guid> _erased = [];

    public AnnotationEditor(IReadOnlyDictionary<ToolKind, ToolStyle> styles, TextMeasurer measure)
    {
        _measure = measure;
        _styles = Enum.GetValues<ToolKind>().ToDictionary(k => k,
            k => (styles.TryGetValue(k, out var s) ? s : ToolStyle.DefaultFor(k)).Sanitize(k));
    }

    public ToolKind? Tool { get; private set; }
    public Guid? SelectedId { get; private set; }
    public TextDraft? Text { get; private set; }
    public bool IsDragging => _operation != Operation.None;
    public bool HasAnnotations => !_document.Items.IsEmpty;
    public bool CanUndo => _document.CanUndo;
    public bool CanRedo => _document.CanRedo;
    public IReadOnlyDictionary<ToolKind, ToolStyle> Styles => _styles;

    /// <summary>O que deve aparecer agora, incluindo o objeto em edição e sem o texto que está na caixa de digitação.</summary>
    public ImmutableList<Annotation> Visible
    {
        get
        {
            var items = _document.Items;
            if (!_erased.IsEmpty) return items.RemoveAll(a => _erased.Contains(a.Id));
            if (Text?.ExistingId is { } hidden) return items.RemoveAll(a => a.Id == hidden);
            if (_draft is not { } d) return items;
            int i = items.FindIndex(a => a.Id == d.Id);
            return i < 0 ? items.Add(d) : items.SetItem(i, d);
        }
    }

    public Annotation? Selected => _draft is { } d && d.Id == SelectedId ? d : _document.Find(SelectedId);

    /// <summary>Tipo cujas opções o painel mostra.</summary>
    public ToolKind? StyleKind => Text is not null ? ToolKind.Text : Selected?.Kind ?? (Tool == ToolKind.ObjectEraser ? null : Tool);

    public ToolStyle? CurrentStyle => Text?.Style ?? Selected?.Style ?? (StyleKind is { } t ? _styles[t] : null);

    public void SelectTool(ToolKind? tool)
    {
        FinishText();
        CancelDrag();
        Tool = tool;
        SelectedId = null;
    }

    /// <summary>Muda o estilo dos próximos objetos de um tipo.</summary>
    public void SetDefaultStyle(ToolKind kind, ToolStyle style) => _styles[kind] = style;

    public void SetStyle(ToolStyle style)
    {
        if (StyleKind is not { } kind) return;
        style = style.Sanitize(kind);
        bool shapeChanged = style.Brush != CurrentStyle!.Brush;
        _styles[kind] = style;
        if (shapeChanged)
        {
            // Trocar entre retângulo e pincel vale para o próximo objeto; o já desenhado não muda de forma.
            SelectTool(kind);
            return;
        }
        if (Text is { } draft) Text = draft with { Style = style };
        else if (_document.Find(SelectedId) is { } selected)
            _document.Put(Measured(selected with { Style = style }), $"estilo:{selected.Id}");
    }

    /// <summary>Indica se o ponto está sobre uma alça do objeto selecionado.</summary>
    public int? HandleAt(PointD p, double scale)
    {
        if (Text is not null || Selected is not { } s) return null;
        int best = -1;
        double distance = (ToleranceDip + 2) * scale;
        for (int i = 0; i < s.Handles.Count; i++)
        {
            double d = s.Handles[i].DistanceTo(p);
            if (d <= distance) (best, distance) = (i, d);
        }
        return best < 0 ? null : best;
    }

    /// <summary>Objeto que um clique neste ponto pegaria.</summary>
    public Annotation? ObjectAt(PointD p, double scale)
    {
        double tolerance = ToleranceDip * scale;
        if (Tool == ToolKind.ObjectEraser) return Visible.FindLast(a => a.HitTest(p, tolerance));
        if (Selected is { } s && (s.HitTest(p, tolerance) || Tool is null && s.Bounds.Contains(p))) return s;
        // Texto e passos são criados com um clique, então clicar sobre um existente o pega em vez de empilhar outro.
        if (Tool is not (null or ToolKind.Text or ToolKind.Step)) return null;
        return _document.Items.FindLast(a => (Tool is null || a.Kind == Tool) && a.HitTest(p, tolerance));
    }

    /// <param name="scale">Escala do monitor, usada no tamanho do que for criado.</param>
    /// <param name="zoom">Aproximação da tela: quanto maior, menor a tolerância do clique em pixels da imagem.</param>
    /// <param name="canDraw">false quando o ponto está fora da área capturada.</param>
    /// <returns>false se o clique não interessa às anotações.</returns>
    public bool PointerDown(PointD p, double scale, bool canDraw, bool isDoubleClick, double zoom = 1)
    {
        double reach = scale / zoom;
        bool wasTyping = Text is not null;
        FinishText();
        _document.Seal();
        _start = p;
        if (Tool == ToolKind.ObjectEraser)
        {
            if (!canDraw) return false;
            (_operation, _reach, SelectedId) = (Operation.Erase, reach, null);
            if (ObjectAt(p, reach) is { } touched) _erased = _erased.Add(touched.Id);
            return true;
        }
        if (HandleAt(p, reach) is { } handle)
        {
            (_operation, _handle, _original) = (Operation.Resize, handle, Selected);
            return true;
        }
        if (ObjectAt(p, reach) is { } hit)
        {
            SelectedId = hit.Id;
            if (hit is TextAnnotation t && (isDoubleClick || Tool == ToolKind.Text)) EditText(t);
            else (_operation, _original) = (Operation.Move, hit);
            return true;
        }
        SelectedId = null;
        if (Tool is not { } tool) return false;
        if (!canDraw) return false;
        if (tool == ToolKind.Text)
        {
            // Clicar fora de um texto em digitação só o conclui; não abre outro.
            if (!wasTyping) Text = new(null, p.Offset(0, -_styles[tool].Size * scale * 0.75), _styles[tool], scale, "");
            return true;
        }
        _operation = Operation.Draw;
        _draft = Create(tool, p, scale);
        SelectedId = _draft.Id;
        return true;
    }

    private Annotation Create(ToolKind tool, PointD p, double scale)
    {
        var (id, style) = (Guid.NewGuid(), _styles[tool]);
        return tool switch
        {
            _ when tool.IsRedaction() && style.Brush => new StrokeAnnotation(id, tool, style, scale, [p]),
            _ when tool.IsRedaction() => new BoxAnnotation(id, tool, style, scale, new(p.X, p.Y, p.X, p.Y)),
            ToolKind.Arrow or ToolKind.Line => new LineAnnotation(id, tool, style, scale, p, p),
            ToolKind.Rectangle or ToolKind.Ellipse => new BoxAnnotation(id, tool, style, scale, new(p.X, p.Y, p.X, p.Y)),
            ToolKind.Pen or ToolKind.Highlighter => new StrokeAnnotation(id, tool, style, scale, [p]),
            ToolKind.Step => new StepAnnotation(id, style, scale, p),
            _ => throw new ArgumentOutOfRangeException(nameof(tool)),
        };
    }

    public void PointerMove(PointD p, bool constrain)
    {
        if (_operation == Operation.Erase)
        {
            EraseTo(p);
            return;
        }
        _draft = (_operation, _draft) switch
        {
            (Operation.Draw, LineAnnotation l) => l with { End = constrain ? Annotation.Snap45(_start, p) : p },
            (Operation.Draw, BoxAnnotation b) => b with { Box = RectD.FromPoints(_start, constrain ? Annotation.Square(_start, p) : p) },
            (Operation.Draw, StrokeAnnotation s) when IsStraight(s, constrain) => s with { Points = [_start, Annotation.Snap45(_start, p)] },
            (Operation.Draw, StrokeAnnotation s) => s.Points[^1].DistanceTo(p) < 1 ? s : s with { Points = s.Points.Add(p) },
            (Operation.Draw, StepAnnotation n) => n with { Center = p },
            (Operation.Move, _) => p == _start ? null : _original!.Move(p.X - _start.X, p.Y - _start.Y),
            (Operation.Resize, _) => p == _start ? null : _original!.Resize(_handle, p, constrain),
            _ => _draft,
        };
    }

    /// <summary>
    /// Apaga o que estiver no caminho desde o último ponto. Áreas ocultadas e traduções ficam: passar por cima de uma seta
    /// não pode revelar o que está sob a tarja. Elas saem com um clique direto.
    /// </summary>
    private void EraseTo(PointD p)
    {
        double tolerance = ToleranceDip * _reach;
        int steps = Math.Max(1, (int)Math.Ceiling(_start.DistanceTo(p) / Math.Max(1, tolerance / 2)));
        for (int i = 1; i <= steps; i++)
        {
            var at = new PointD(_start.X + (p.X - _start.X) * i / steps, _start.Y + (p.Y - _start.Y) * i / steps);
            _erased = _erased.Union(_document.Items.Where(a => !a.Kind.IsRedaction() && a.Kind != ToolKind.Translation && a.HitTest(at, tolerance)).Select(a => a.Id));
        }
        _start = p;
    }

    /// <summary>
    /// O marca-texto é reto e Shift o libera; nos outros traços é o contrário. Depois de livre, o marca-texto
    /// continua livre, para soltar o Shift um instante antes do mouse não apagar o desenho.
    /// </summary>
    private static bool IsStraight(StrokeAnnotation s, bool shift) =>
        s.Kind == ToolKind.Highlighter ? !shift && s.Points.Count <= 2 : shift;

    public void PointerUp()
    {
        if (_operation == Operation.Erase)
        {
            var erased = _erased;
            (_operation, _erased) = (Operation.None, []);
            _document.Apply(all => all.RemoveAll(a => erased.Contains(a.Id)));
            return;
        }
        var (operation, draft) = (_operation, _draft);
        (_operation, _draft, _original) = (Operation.None, null, null);
        if (operation == Operation.None || draft is null) return;
        if (draft.IsMeaningful) _document.Put(Measured(draft));
        else if (operation == Operation.Draw) SelectedId = null;
    }

    public bool CancelDrag()
    {
        if (!IsDragging) return false;
        if (_operation == Operation.Draw) SelectedId = null;
        (_operation, _draft, _original, _erased) = (Operation.None, null, null, []);
        return true;
    }

    /// <summary>Um passo do Esc: texto, arrasto, ferramenta, seleção de objeto.</summary>
    /// <returns>false se não havia nada para sair.</returns>
    public bool Escape()
    {
        if (Text is not null) { FinishText(); return true; }
        if (CancelDrag()) return true;
        if (Tool is not null) { SelectTool(null); return true; }
        if (SelectedId is not null) { SelectedId = null; return true; }
        return false;
    }

    /// <summary>Muda vários objetos de uma vez, sem depender da ferramenta ativa.</summary>
    public void Apply(Func<ImmutableList<Annotation>, ImmutableList<Annotation>> change, string? merge = null)
    {
        _document.Apply(change, merge);
        if (_operation != Operation.Draw && _document.Find(SelectedId) is null) SelectedId = null;
    }

    public void DeleteSelected()
    {
        if (IsDragging || SelectedId is not { } id) return;
        SelectedId = null;
        _document.Remove(id);
    }

    public bool Nudge(double dx, double dy)
    {
        if (IsDragging || _document.Find(SelectedId) is not { } s) return false;
        _document.Put(s.Move(dx, dy), $"mover:{s.Id}");
        return true;
    }

    public void Undo() => TimeTravel(_document.Undo);
    public void Redo() => TimeTravel(_document.Redo);

    private void TimeTravel(Action action)
    {
        FinishText();
        CancelDrag();
        action();
        if (_document.Find(SelectedId) is null) SelectedId = null;
    }

    private void EditText(TextAnnotation t) => Text = new(t.Id, t.Position, t.Style, t.Scale, t.Text);

    public void TypeText(string text)
    {
        if (Text is { } t) Text = t with { Text = text };
    }

    /// <summary>Conclui a digitação. Texto vazio some; se era uma anotação existente, ela é apagada.</summary>
    public void FinishText()
    {
        if (Text is not { } t) return;
        Text = null;
        _document.Seal();
        var result = new TextAnnotation(t.ExistingId ?? Guid.NewGuid(), t.Style, t.Scale, t.Position, t.Text.TrimEnd(), 0, 0);
        if (result.IsMeaningful)
        {
            _document.Put(Measured(result));
            SelectedId = result.Id;
        }
        else
        {
            SelectedId = null;
            if (t.ExistingId is { } id) _document.Remove(id);
        }
    }

    private Annotation Measured(Annotation a) => a is TextAnnotation t ? t.Measure(_measure) : a;
}
