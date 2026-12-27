using WINsnap.Core.Annotations;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;

namespace WINsnap.Core.Overlay;

public enum CursorShape { Cross, Text, Move, Horizontal, Vertical, DiagonalDown, DiagonalUp }

/// <summary>Estado de uma captura congelada, sem dependência de interface gráfica.</summary>
public sealed class OverlaySession
{
    private const int DragThresholdDip = 4;
    private const int HandleToleranceDip = 7;

    private readonly IReadOnlyList<PixelRect> _windows;
    private readonly SelectionEditor _editor;
    private PixelPoint? _pressed;
    private bool _pickWindow;

    /// <param name="windows">Janelas visíveis, da frente para trás.</param>
    public OverlaySession(FrozenScreen screen, IReadOnlyList<PixelRect> windows, PixelPoint cursor, AnnotationEditor annotations)
    {
        Screen = screen;
        Monitors = [.. screen.Frames.Select(f => f.Monitor)];
        Annotations = annotations;
        _windows = windows;
        _editor = new SelectionEditor(screen.Bounds);
        Cursor = cursor;
        ToolbarMonitor = MonitorLayout.At(Monitors, cursor);
        Hover = FindTarget(cursor);
    }

    public event Action? Changed;
    /// <summary>Clique simples antes de haver seleção.</summary>
    public event Action<PixelColor>? ColorPicked;

    public FrozenScreen Screen { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public AnnotationEditor Annotations { get; }
    public PixelPoint Cursor { get; private set; }
    public PixelRect? Hover { get; private set; }
    public string? Error { get; private set; }
    /// <summary>Monitor onde o mouse foi solto; é nele que a barra aparece.</summary>
    public MonitorInfo ToolbarMonitor { get; private set; }

    public PixelRect? Selection => _editor.Selection;
    public bool IsEditing => _editor.IsEditing;
    public bool ShowMagnifier => Selection is null || IsEditing;
    public bool ShowToolbar => Selection is not null && !IsEditing;

    /// <summary>Área que as ações usam: a seleção ou, antes dela, o alvo destacado.</summary>
    public PixelRect? Target => Selection ?? Hover;

    private static PointD Center(PixelPoint p) => new(p.X + 0.5, p.Y + 0.5);

    /// <param name="pickWindow">Ctrl pressionado: o clique seleciona a janela destacada em vez de copiar a cor.</param>
    public void PointerDown(PixelPoint p, bool isDoubleClick = false, bool pickWindow = false)
    {
        Cursor = p;
        Error = null;
        var handle = SelectionHandleAt(p);
        if (Selection is null) (_pressed, _pickWindow) = (p, pickWindow);
        else if (handle is not (SelectionHandle.None or SelectionHandle.Move) && Annotations.HandleAt(Center(p), ScaleAtCursor) is null)
        {
            Annotations.FinishText();
            _editor.BeginEdit(handle, p);
        }
        else if (!Annotations.PointerDown(Center(p), ScaleAtCursor, Selection.Value.Contains(p), isDoubleClick) && Annotations.Tool is null)
        {
            if (handle == SelectionHandle.Move) _editor.BeginEdit(handle, p);
            else _pressed = p;
        }
        Notify();
    }

    public void PointerMove(PixelPoint p, bool constrain = false)
    {
        if (p == Cursor) return;
        Cursor = p;
        if (_pressed is { } start && IsDrag(start, p))
        {
            _pressed = null;
            _editor.BeginCreate(start);
        }
        _editor.Update(p);
        Annotations.PointerMove(Center(p), constrain);
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    public void PointerUp(PixelPoint p, bool constrain = false)
    {
        PointerMove(p, constrain);
        bool click = _pressed is not null && Selection is null;
        _pressed = null;
        if (click && !_pickWindow && Screen.ColorAt(p) is { } color)
        {
            ColorPicked?.Invoke(color);
            return;
        }
        if (click && FindTarget(p) is { } target)
        {
            _editor.Set(target);
            ToolbarMonitor = MonitorLayout.At(Monitors, p);
        }
        if (_editor.IsEditing) ToolbarMonitor = MonitorLayout.At(Monitors, p);
        _editor.End();
        Annotations.PointerUp();
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    /// <summary>Cancela um arrasto em andamento. Retorna false se não havia nenhum.</summary>
    public bool CancelPointer()
    {
        if (_pressed is null && !IsEditing && !Annotations.IsDragging) return false;
        _pressed = null;
        _editor.CancelEdit();
        Annotations.CancelDrag();
        Hover = Selection is null ? FindTarget(Cursor) : null;
        Notify();
        return true;
    }

    /// <summary>Esc: cancela o arrasto, depois sai da ferramenta. Retorna false quando a captura deve fechar.</summary>
    public bool Escape()
    {
        if (CancelPointer()) return true;
        if (!Annotations.Escape()) return false;
        Notify();
        return true;
    }

    /// <summary>Aplica uma ação às anotações e atualiza a tela.</summary>
    public void Edit(Action<AnnotationEditor> action)
    {
        action(Annotations);
        Notify();
    }

    public void Nudge(int dx, int dy)
    {
        if (!Annotations.Nudge(dx, dy)) _editor.Nudge(dx, dy);
        Notify();
    }

    public void NudgeSize(int dx, int dy) { _editor.NudgeSize(dx, dy); Notify(); }

    public void SetError(string? message) { Error = message; Notify(); }

    public CursorShape CursorShape
    {
        get
        {
            if (Selection is not { } selection) return CursorShape.Cross;
            var p = Center(Cursor);
            if (Annotations.HandleAt(p, ScaleAtCursor) is { } i) return ShapeOf(Annotations.Selected!, i);
            var handle = SelectionHandleAt(Cursor);
            if (handle is not (SelectionHandle.None or SelectionHandle.Move)) return ShapeOf(handle);
            if (Annotations.ObjectAt(p, ScaleAtCursor) is { } o)
                return Annotations.Tool == ToolKind.Text && o.Kind == ToolKind.Text ? CursorShape.Text : CursorShape.Move;
            if (Annotations.Tool is { } tool) return tool == ToolKind.Text && selection.Contains(Cursor) ? CursorShape.Text : CursorShape.Cross;
            return handle == SelectionHandle.Move ? CursorShape.Move : CursorShape.Cross;
        }
    }

    private static CursorShape ShapeOf(SelectionHandle handle) => handle switch
    {
        SelectionHandle.Left or SelectionHandle.Right => CursorShape.Horizontal,
        SelectionHandle.Top or SelectionHandle.Bottom => CursorShape.Vertical,
        SelectionHandle.Left | SelectionHandle.Top or SelectionHandle.Right | SelectionHandle.Bottom => CursorShape.DiagonalDown,
        _ => CursorShape.DiagonalUp,
    };

    private static CursorShape ShapeOf(Annotation a, int handle) => a.Handles.Count switch
    {
        8 => (handle % 4) switch { 0 => CursorShape.DiagonalDown, 1 => CursorShape.Vertical, 2 => CursorShape.DiagonalUp, _ => CursorShape.Horizontal },
        4 => handle % 2 == 0 ? CursorShape.DiagonalDown : CursorShape.DiagonalUp,
        _ => CursorShape.Move,
    };

    /// <summary>Com uma ferramenta ativa só as oito alças contam, para dar para desenhar junto à borda.</summary>
    private SelectionHandle SelectionHandleAt(PixelPoint p)
    {
        var handle = _editor.HitTest(p, Scaled(HandleToleranceDip));
        if (Annotations.Tool is null || handle is SelectionHandle.None or SelectionHandle.Move) return handle;
        var s = Selection!.Value;
        int reach = Scaled(HandleToleranceDip);
        bool nearX = Near(p.X, s.X) || Near(p.X, s.X + s.Width / 2) || Near(p.X, s.Right);
        bool nearY = Near(p.Y, s.Y) || Near(p.Y, s.Y + s.Height / 2) || Near(p.Y, s.Bottom);
        return nearX && nearY ? handle : s.Contains(p) ? SelectionHandle.Move : SelectionHandle.None;
        bool Near(int a, int b) => Math.Abs(a - b) <= reach;
    }

    private void Notify() => Changed?.Invoke();

    private double ScaleAtCursor => MonitorLayout.At(Monitors, Cursor).Scale;

    private int Scaled(int dip) => (int)Math.Round(dip * ScaleAtCursor);

    private bool IsDrag(PixelPoint a, PixelPoint b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) >= Scaled(DragThresholdDip);

    private PixelRect? FindTarget(PixelPoint p)
    {
        foreach (var w in _windows)
            if (w.Contains(p)) return w.Intersect(Screen.Bounds);
        return MonitorLayout.At(Monitors, p).Bounds;
    }
}
