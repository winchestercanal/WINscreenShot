using WINsnap.Core.Annotations;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Ocr;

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
    private bool _pickWindow, _dragging, _dragView, _selectingText;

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
    /// <summary>O modo Texto precisa reconhecer a área de novo.</summary>
    public event Action? TextNeeded;
    /// <summary>Área definida em uma captura direta de texto.</summary>
    public event Action? TextAreaChosen;

    public FrozenScreen Screen { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public AnnotationEditor Annotations { get; }
    public Viewport View { get; } = new();
    /// <summary>Captura aberta pelo atalho de texto: definir a área já copia o texto.</summary>
    public bool IsTextCapture { get; init; }
    public bool TextMode { get; private set; }
    /// <summary>Texto reconhecido, ou nulo enquanto a leitura não termina.</summary>
    public TextSelection? Text { get; private set; }
    /// <summary>Pixel da captura sob o mouse, já descontado o zoom.</summary>
    public PixelPoint Cursor { get; private set; }
    public PixelRect? Hover { get; private set; }
    public string? Error { get; private set; }
    /// <summary>Monitor onde o mouse foi solto; é nele que a barra aparece.</summary>
    public MonitorInfo ToolbarMonitor { get; private set; }

    public PixelRect? Selection => _editor.Selection;
    public bool IsEditing => _editor.IsEditing;
    public bool ShowMagnifier => Selection is null || IsEditing;
    public bool ShowToolbar => Selection is not null && !IsEditing && !IsTextCapture;

    /// <summary>Área que as ações usam: a seleção ou, antes dela, o alvo destacado.</summary>
    public PixelRect? Target => Selection ?? Hover;

    private static PointD Center(PixelPoint p) => new(p.X + 0.5, p.Y + 0.5);

    /// <param name="pickWindow">Ctrl pressionado: o clique seleciona a janela destacada em vez de copiar a cor.</param>
    public void PointerDown(PixelPoint p, bool isDoubleClick = false, bool pickWindow = false)
    {
        _dragView = MonitorLayout.At(Monitors, p) == View.Monitor;
        _dragging = true;
        p = Cursor = ToImage(p);
        Error = null;
        var handle = SelectionHandleAt(p);
        if (Selection is null) (_pressed, _pickWindow) = (p, pickWindow);
        else if (handle is not (SelectionHandle.None or SelectionHandle.Move) && (TextMode || Annotations.HandleAt(Center(p), ReachAtCursor) is null))
        {
            Annotations.FinishText();
            _editor.BeginEdit(handle, p);
        }
        else if (TextMode) SelectText(Center(p), isDoubleClick);
        else if (!Annotations.PointerDown(Center(p), ScaleAtCursor, Selection.Value.Contains(p), isDoubleClick, ZoomAtCursor) && Annotations.Tool is null)
        {
            if (handle == SelectionHandle.Move) _editor.BeginEdit(handle, p);
            else _pressed = p;
        }
        Notify();
    }

    public void PointerMove(PixelPoint p, bool constrain = false)
    {
        p = ToImage(p);
        if (p == Cursor) return;
        Cursor = p;
        if (_pressed is { } start && IsDrag(start, p))
        {
            _pressed = null;
            _editor.BeginCreate(start);
        }
        _editor.Update(p);
        if (_selectingText) Text?.Extend(Center(p));
        Annotations.PointerMove(Center(p), constrain);
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    public void PointerUp(PixelPoint p, bool constrain = false)
    {
        PointerMove(p, constrain);
        p = Cursor;
        (_dragging, _selectingText) = (false, false);
        bool click = _pressed is not null && Selection is null;
        _pressed = null;
        if (click && !_pickWindow && !IsTextCapture && Screen.ColorAt(p) is { } color)
        {
            ColorPicked?.Invoke(color);
            return;
        }
        if (click && FindTarget(p) is { } target)
        {
            _editor.Set(target);
            ToolbarMonitor = MonitorLayout.At(Monitors, p);
        }
        bool areaChanged = click || _editor.IsEditing;
        if (_editor.IsEditing) ToolbarMonitor = MonitorLayout.At(Monitors, p);
        _editor.End();
        Annotations.PointerUp();
        Hover = Selection is null ? FindTarget(p) : null;
        if (areaChanged) RefreshText();
        Notify();
        if (areaChanged && IsTextCapture && Selection is not null) TextAreaChosen?.Invoke();
    }

    /// <summary>Cancela um arrasto em andamento. Retorna false se não havia nenhum.</summary>
    public bool CancelPointer()
    {
        if (_pressed is null && !IsEditing && !Annotations.IsDragging) return false;
        _pressed = null;
        _dragging = false;
        _editor.CancelEdit();
        Annotations.CancelDrag();
        Hover = Selection is null ? FindTarget(Cursor) : null;
        Notify();
        return true;
    }

    /// <summary>Esc: cancela o arrasto, sai do texto, da ferramenta e do zoom. Retorna false quando a captura deve fechar.</summary>
    public bool Escape()
    {
        if (CancelPointer()) return true;
        if (Text is { HasSelection: true }) Text.Clear();
        else if (TextMode) LeaveTextMode();
        else if (!Annotations.Escape())
        {
            if (!View.IsZoomed) return false;
            View.Reset();
        }
        Notify();
        return true;
    }

    /// <summary>Aplica uma ação às anotações e atualiza a tela.</summary>
    public void Edit(Action<AnnotationEditor> action)
    {
        var before = Annotations.Visible;
        action(Annotations);
        if (Annotations.Tool is not null) LeaveTextMode();
        else if (before != Annotations.Visible) RefreshText(); // o que está oculto não pode ser lido
        Notify();
    }

    public void ToggleTextMode()
    {
        if (Selection is null) return;
        if (TextMode) LeaveTextMode();
        else
        {
            Annotations.SelectTool(null);
            TextMode = true;
            RefreshText();
        }
        Notify();
    }

    public void SetText(TextSelection? text)
    {
        if (!TextMode) return;
        Text = text;
        Notify();
    }

    public void SelectAllText()
    {
        Text?.SelectAll();
        Notify();
    }

    /// <summary>Volta ao modo de seleção de objetos.</summary>
    public void LeaveTextMode() => (TextMode, Text, _selectingText) = (false, null, false);

    private void RefreshText()
    {
        if (!TextMode) return;
        Text = null;
        TextNeeded?.Invoke();
    }

    private void SelectText(PointD p, bool isDoubleClick)
    {
        if (isDoubleClick) Text?.SelectWordAt(p);
        else
        {
            Text?.Begin(p);
            _selectingText = true;
        }
    }

    /// <summary>Scroll do mouse: só depois de haver uma seleção.</summary>
    public void Zoom(PixelPoint screen, int steps)
    {
        if (Selection is null || IsEditing) return;
        View.Step(MonitorLayout.At(Monitors, screen), screen, steps);
        Cursor = ToImage(screen);
        Notify();
    }

    public void BeginPan(PixelPoint screen) => View.BeginPan(screen);

    public void PanTo(PixelPoint screen)
    {
        View.PanTo(screen);
        Notify();
    }

    /// <summary>Durante um arrasto vale o monitor com zoom, mesmo que o mouse saia dele.</summary>
    private PixelPoint ToImage(PixelPoint screen) =>
        View.IsZoomed && (_dragging && _dragView || MonitorLayout.At(Monitors, screen) == View.Monitor) ? View.ToImage(screen) : screen;

    public void Nudge(int dx, int dy)
    {
        if (!TextMode && Annotations.Nudge(dx, dy)) { Notify(); return; }
        _editor.Nudge(dx, dy);
        RefreshText();
        Notify();
    }

    public void NudgeSize(int dx, int dy) { _editor.NudgeSize(dx, dy); RefreshText(); Notify(); }

    public void SetError(string? message) { Error = message; Notify(); }

    public CursorShape CursorShape
    {
        get
        {
            if (Selection is not { } selection) return CursorShape.Cross;
            var p = Center(Cursor);
            if (!TextMode && Annotations.HandleAt(p, ReachAtCursor) is { } i) return ShapeOf(Annotations.Selected!, i);
            var handle = SelectionHandleAt(Cursor);
            if (handle is not (SelectionHandle.None or SelectionHandle.Move)) return ShapeOf(handle);
            if (TextMode) return selection.Contains(Cursor) ? CursorShape.Text : CursorShape.Cross;
            if (Annotations.ObjectAt(p, ReachAtCursor) is { } o)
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

    private MonitorInfo MonitorAtCursor => MonitorLayout.At(Monitors, Cursor);
    private double ScaleAtCursor => MonitorAtCursor.Scale;
    private double ZoomAtCursor => MonitorAtCursor == View.Monitor ? View.Zoom : 1;
    /// <summary>Pixels da imagem por DIP na tela.</summary>
    private double ReachAtCursor => ScaleAtCursor / ZoomAtCursor;

    private int Scaled(int dip) => Math.Max(1, (int)Math.Round(dip * ReachAtCursor));

    private bool IsDrag(PixelPoint a, PixelPoint b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) >= Scaled(DragThresholdDip);

    private PixelRect? FindTarget(PixelPoint p)
    {
        foreach (var w in _windows)
            if (w.Contains(p)) return w.Intersect(Screen.Bounds);
        return MonitorLayout.At(Monitors, p).Bounds;
    }
}
