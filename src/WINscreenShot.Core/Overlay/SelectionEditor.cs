using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Core.Overlay;

[Flags]
public enum SelectionHandle
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    Move = 16,
}

/// <summary>Cria, move e redimensiona a seleção, sempre em pixels físicos e dentro da área virtual.</summary>
public sealed class SelectionEditor(PixelRect bounds)
{
    private enum Mode { Idle, Creating, Moving, Resizing }

    private Mode _mode;
    private SelectionHandle _handle;
    private PixelPoint _start;
    private PixelRect _original;
    private PixelRect? _beforeEdit;

    public PixelRect? Selection { get; private set; }
    public bool IsEditing => _mode != Mode.Idle;

    public void Set(PixelRect rect)
    {
        var r = rect.Intersect(bounds);
        Selection = r.IsEmpty ? null : r;
        _mode = Mode.Idle;
    }

    public SelectionHandle HitTest(PixelPoint p, int tolerance)
    {
        if (Selection is not { } s) return SelectionHandle.None;
        if (p.X < s.X - tolerance || p.X >= s.Right + tolerance || p.Y < s.Y - tolerance || p.Y >= s.Bottom + tolerance)
            return SelectionHandle.None;

        // Em seleções pequenas a tolerância interna diminui para sobrar área de mover.
        int ix = Math.Min(tolerance, s.Width / 4), iy = Math.Min(tolerance, s.Height / 4);
        var h = SelectionHandle.None;
        if (p.X < s.X + ix) h |= SelectionHandle.Left;
        else if (p.X >= s.Right - ix) h |= SelectionHandle.Right;
        if (p.Y < s.Y + iy) h |= SelectionHandle.Top;
        else if (p.Y >= s.Bottom - iy) h |= SelectionHandle.Bottom;
        return h == SelectionHandle.None ? SelectionHandle.Move : h;
    }

    public void BeginCreate(PixelPoint anchor)
    {
        Begin(Mode.Creating, anchor);
        Selection = PixelRect.FromPixels(anchor, anchor).Intersect(bounds);
    }

    public void BeginEdit(SelectionHandle handle, PixelPoint p)
    {
        if (Selection is not { } s || handle == SelectionHandle.None) return;
        Begin(handle == SelectionHandle.Move ? Mode.Moving : Mode.Resizing, p);
        _handle = handle;
        _original = s;
    }

    private void Begin(Mode mode, PixelPoint p)
    {
        _beforeEdit = Selection;
        _mode = mode;
        _start = p;
    }

    public void Update(PixelPoint p)
    {
        switch (_mode)
        {
            case Mode.Creating:
                Selection = PixelRect.FromPixels(_start, Clamp(p));
                break;
            case Mode.Moving:
                Selection = MoveTo(_original, _original.X + p.X - _start.X, _original.Y + p.Y - _start.Y);
                break;
            case Mode.Resizing when p == _start:
                Selection = _original;
                break;
            case Mode.Resizing:
                p = Clamp(p);
                var (l, r) = ResizeAxis(_original.X, _original.Right, p.X, _handle.HasFlag(SelectionHandle.Left), _handle.HasFlag(SelectionHandle.Right));
                var (t, b) = ResizeAxis(_original.Y, _original.Bottom, p.Y, _handle.HasFlag(SelectionHandle.Top), _handle.HasFlag(SelectionHandle.Bottom));
                Selection = PixelRect.FromEdges(l, t, r, b);
                break;
        }
    }

    public void End() => _mode = Mode.Idle;

    /// <summary>Desfaz a edição em andamento e volta à seleção anterior.</summary>
    public void CancelEdit()
    {
        if (!IsEditing) return;
        Selection = _beforeEdit;
        _mode = Mode.Idle;
    }

    public void Nudge(int dx, int dy)
    {
        if (Selection is { } s && !IsEditing) Selection = MoveTo(s, s.X + dx, s.Y + dy);
    }

    /// <summary>Desloca as bordas direita e inferior.</summary>
    public void NudgeSize(int dx, int dy)
    {
        if (Selection is not { } s || IsEditing) return;
        Selection = PixelRect.FromEdges(s.X, s.Y,
            Math.Clamp(s.Right + dx, s.X + 1, bounds.Right),
            Math.Clamp(s.Bottom + dy, s.Y + 1, bounds.Bottom));
    }

    private PixelRect MoveTo(PixelRect r, int x, int y) => r with
    {
        X = Math.Clamp(x, bounds.X, bounds.Right - r.Width),
        Y = Math.Clamp(y, bounds.Y, bounds.Bottom - r.Height),
    };

    private PixelPoint Clamp(PixelPoint p) =>
        new(Math.Clamp(p.X, bounds.X, bounds.Right - 1), Math.Clamp(p.Y, bounds.Y, bounds.Bottom - 1));

    private static (int Low, int High) ResizeAxis(int low, int high, int p, bool dragLow, bool dragHigh)
    {
        if (!dragLow && !dragHigh) return (low, high);
        int fixedPixel = dragLow ? high - 1 : low;
        return (Math.Min(fixedPixel, p), Math.Max(fixedPixel, p) + 1);
    }
}
