using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;

namespace WINsnap.Core.Overlay;

/// <summary>Estado de uma captura congelada, sem dependência de interface gráfica.</summary>
public sealed class OverlaySession
{
    private const int DragThresholdDip = 4;
    private const int HandleToleranceDip = 7;

    private readonly IReadOnlyList<PixelRect> _windows;
    private readonly SelectionEditor _editor;
    private PixelPoint? _pressed;

    /// <param name="windows">Janelas visíveis, da frente para trás.</param>
    public OverlaySession(FrozenScreen screen, IReadOnlyList<PixelRect> windows, PixelPoint cursor)
    {
        Screen = screen;
        Monitors = [.. screen.Frames.Select(f => f.Monitor)];
        _windows = windows;
        _editor = new SelectionEditor(screen.Bounds);
        Cursor = cursor;
        Hover = FindTarget(cursor);
    }

    public event Action? Changed;

    public FrozenScreen Screen { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public PixelPoint Cursor { get; private set; }
    public PixelRect? Hover { get; private set; }
    public string? Error { get; private set; }

    public PixelRect? Selection => _editor.Selection;
    public bool IsEditing => _editor.IsEditing;
    public bool ShowMagnifier => Selection is null || IsEditing;
    public SelectionHandle HandleAtCursor => _editor.HitTest(Cursor, Scaled(HandleToleranceDip));

    /// <summary>Área que as ações usam: a seleção ou, antes dela, o alvo destacado.</summary>
    public PixelRect? Target => Selection ?? Hover;

    public void PointerDown(PixelPoint p)
    {
        Cursor = p;
        var handle = HandleAtCursor;
        if (handle != SelectionHandle.None) _editor.BeginEdit(handle, p);
        else _pressed = p;
        Notify();
    }

    public void PointerMove(PixelPoint p)
    {
        if (p == Cursor) return;
        Cursor = p;
        if (_pressed is { } start && IsDrag(start, p))
        {
            _pressed = null;
            _editor.BeginCreate(start);
        }
        _editor.Update(p);
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    public void PointerUp(PixelPoint p)
    {
        PointerMove(p);
        if (_pressed is not null)
        {
            _pressed = null;
            if (FindTarget(p) is { } target) _editor.Set(target);
        }
        _editor.End();
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    /// <summary>Cancela um arrasto em andamento. Retorna false se não havia nenhum.</summary>
    public bool CancelPointer()
    {
        if (_pressed is null && !IsEditing) return false;
        _pressed = null;
        _editor.CancelEdit();
        Hover = Selection is null ? FindTarget(Cursor) : null;
        Notify();
        return true;
    }

    public void Nudge(int dx, int dy) { _editor.Nudge(dx, dy); Notify(); }
    public void NudgeSize(int dx, int dy) { _editor.NudgeSize(dx, dy); Notify(); }

    public void SetError(string? message) { Error = message; Notify(); }

    private void Notify() => Changed?.Invoke();

    private int Scaled(int dip) => (int)Math.Round(dip * MonitorLayout.At(Monitors, Cursor).Scale);

    private bool IsDrag(PixelPoint a, PixelPoint b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) >= Scaled(DragThresholdDip);

    private PixelRect? FindTarget(PixelPoint p)
    {
        foreach (var w in _windows)
            if (w.Contains(p)) return w.Intersect(Screen.Bounds);
        return MonitorLayout.At(Monitors, p).Bounds;
    }
}
