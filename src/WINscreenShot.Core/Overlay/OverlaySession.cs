using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Translation;

namespace WINscreenShot.Core.Overlay;

/// <summary>O que um clique sem arrastar faz antes de haver seleção.</summary>
public enum ClickAction { CopyColor, CaptureWindow }

public enum CursorShape { Cross, Text, Hand, Move, Horizontal, Vertical, DiagonalDown, DiagonalUp }

/// <summary>Estado de uma captura congelada, sem dependência de interface gráfica.</summary>
public sealed class OverlaySession
{
    private const int DragThresholdDip = 4;
    private const int HandleToleranceDip = 7;
    /// <summary>Raio do botão que remove uma detecção, também usado no desenho.</summary>
    public const double RemoveRadiusDip = 8;

    private readonly IReadOnlyList<PixelRect> _windows;
    private readonly SelectionEditor _editor;
    private PixelPoint? _pressed;
    private PointD? _areaStart;
    private PixelRect? _scanned, _translated;
    private bool _dragging, _dragView, _selectingText;
    private Action<PixelColor>? _sample;
    private PixelPoint? _samplePress;
    private bool _sampleReady;
    private PixelBuffer? _flat;

    /// <param name="windows">Janelas visíveis, da frente para trás.</param>
    public OverlaySession(FrozenScreen screen, IReadOnlyList<PixelRect> windows, PixelPoint cursor, AnnotationEditor annotations, SensitiveReview? review = null)
    {
        Screen = screen;
        Monitors = [.. screen.Frames.Select(f => f.Monitor)];
        Annotations = annotations;
        Review = review ?? new(annotations, ToolKind.Bar, new HashSet<SensitiveKind>());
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
    /// <summary>A área precisa ser analisada em busca de dados sensíveis.</summary>
    public event Action? ScanNeeded;
    /// <summary>Área definida em uma captura direta de texto.</summary>
    public event Action? TextAreaChosen;
    /// <summary>A área, ou o trecho selecionado, precisa ser traduzida.</summary>
    public event Action? TranslationNeeded;
    /// <summary>O painel fechou: uma tradução em andamento não interessa mais.</summary>
    public event Action? TranslationClosed;

    public FrozenScreen Screen { get; }
    public IReadOnlyList<MonitorInfo> Monitors { get; }
    public AnnotationEditor Annotations { get; }
    public Viewport View { get; } = new();
    /// <summary>Captura aberta pelo atalho de texto: definir a área já copia o texto.</summary>
    public bool IsTextCapture { get; init; }
    /// <summary>Captura aberta pelo atalho de tradução: definir a área já traduz.</summary>
    public bool IsTranslateCapture { get; init; }
    /// <summary>Ação do botão esquerdo; o direito faz a outra.</summary>
    public ClickAction LeftClick { get; init; }
    /// <summary>Formato em que a cor é mostrada e copiada.</summary>
    public ColorFormat ColorFormat { get; init; }
    /// <summary>Cor sob o mouse quando o painel de cores foi aberto; nulo com ele fechado.</summary>
    public PixelColor? Palette { get; private set; }
    /// <summary>Ponto da tela onde o painel de cores foi pedido.</summary>
    public PixelPoint PaletteAt { get; private set; }
    /// <summary>Conta-gotas ativo: o próximo clique, ou o fim do arrasto, escolhe a cor de um pixel.</summary>
    public bool Sampling => _sample is not null;
    /// <summary>Monta a área com as anotações, para o conta-gotas ver o mesmo que o usuário.</summary>
    public Func<PixelRect, PixelBuffer>? Flatten { get; set; }
    /// <summary>Painel da tradução aberto. Não é um modo: as ferramentas continuam funcionando.</summary>
    public bool TranslationOpen { get; private set; }
    public TranslationState Translation { get; private set; } = TranslationState.Reading;
    public bool TextMode { get; private set; }
    public SensitiveReview Review { get; }
    /// <summary>Revisão dos dados sensíveis: remover, acrescentar e escolher categorias.</summary>
    public bool ReviewMode { get; private set; }
    /// <summary>A análise ainda não terminou.</summary>
    public bool IsScanning { get; private set; }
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
    public bool ShowMagnifier => Palette is null && (Selection is null || IsEditing || Sampling);
    public bool ShowToolbar => Selection is not null && !IsEditing && !IsTextCapture && !Sampling;

    /// <summary>Área que as ações usam: a seleção ou, antes dela, o alvo destacado.</summary>
    public PixelRect? Target => Selection ?? Hover;

    private static PointD Center(PixelPoint p) => new(p.X + 0.5, p.Y + 0.5);

    public void PointerDown(PixelPoint p, bool isDoubleClick = false)
    {
        if (ClosePalette()) return; // clicar fora só fecha o painel
        if (Sampling)
        {
            (_samplePress, _sampleReady) = (null, true);
            PointerMove(p);
            return;
        }
        _dragView = MonitorLayout.At(Monitors, p) == View.Monitor;
        _dragging = true;
        p = Cursor = ToImage(p);
        Error = null;
        var handle = SelectionHandleAt(p);
        if (Selection is null) _pressed = p;
        else if (RemoveButtonAt(Center(p)) is null && handle is not (SelectionHandle.None or SelectionHandle.Move) && (TextMode || ReviewMode || Annotations.HandleAt(Center(p), ReachAtCursor) is null))
        {
            Annotations.FinishText();
            _editor.BeginEdit(handle, p);
        }
        else if (TextMode) SelectText(Center(p), isDoubleClick);
        else if (ReviewMode) PressReview(p);
        else if (!Annotations.PointerDown(Center(p), ScaleAtCursor, Selection.Value.Contains(p), isDoubleClick, ZoomAtCursor) && Annotations.Tool is null)
        {
            if (handle == SelectionHandle.Move) _editor.BeginEdit(handle, p);
            else _pressed = p;
        }
        Notify();
    }

    public void PointerMove(PixelPoint p, bool constrain = false)
    {
        if (_samplePress is { } press && Math.Max(Math.Abs(p.X - press.X), Math.Abs(p.Y - press.Y)) >= DragThresholdDip * MonitorLayout.At(Monitors, p).Scale)
            (_samplePress, _sampleReady) = (null, true); // saiu do botão: soltar já escolhe
        p = ToImage(p);
        if (p == Cursor || Palette is not null) return;
        Cursor = p;
        if (Sampling)
        {
            Notify();
            return;
        }
        if (_pressed is { } start && IsDrag(start, p))
        {
            _pressed = null;
            _editor.BeginCreate(start);
        }
        _editor.Update(p);
        if (_selectingText) Text?.Extend(Center(p));
        if (_areaStart is { } area && (Review.Draft is not null || area.DistanceTo(Center(p)) >= Scaled(DragThresholdDip)))
            Review.Draft = Clip(RectD.FromPoints(area, Center(p)));
        Annotations.PointerMove(Center(p), constrain);
        Hover = Selection is null ? FindTarget(p) : null;
        Notify();
    }

    public void PointerUp(PixelPoint p, bool constrain = false)
    {
        PointerMove(p, constrain);
        p = Cursor;
        if (Sampling)
        {
            _samplePress = null; // clique no botão: espera o clique no pixel
            if (_sampleReady && ColorAt(p) is { } sampled) EndSampling(sampled);
            return;
        }
        (_dragging, _selectingText) = (false, false);
        ReleaseReview();
        bool click = _pressed is not null && Selection is null;
        _pressed = null;
        if (click)
        {
            Click(p, LeftClick);
            return;
        }
        bool areaChanged = _editor.IsEditing;
        if (_editor.IsEditing) ToolbarMonitor = MonitorLayout.At(Monitors, p);
        _editor.End();
        Annotations.PointerUp();
        Hover = Selection is null ? FindTarget(p) : null;
        if (areaChanged) AreaChanged();
        Notify();
        if (areaChanged) AreaChosen();
    }

    /// <summary>Clique com o botão direito: só vale antes de haver seleção.</summary>
    public void RightClick(PixelPoint p)
    {
        if (EndSampling() || ClosePalette() || Selection is not null || _pressed is not null || IsEditing) return;
        PointerMove(p);
        Click(Cursor, LeftClick == ClickAction.CopyColor ? ClickAction.CaptureWindow : ClickAction.CopyColor);
    }

    /// <summary>As capturas de texto e de tradução não usam cor: nelas, qualquer clique escolhe a janela.</summary>
    private void Click(PixelPoint p, ClickAction action)
    {
        if (action == ClickAction.CopyColor && !IsTextCapture && !IsTranslateCapture && Screen.ColorAt(p) is { } color)
        {
            ColorPicked?.Invoke(color);
            return;
        }
        if (FindTarget(p) is not { } target) return;
        _editor.Set(target);
        ToolbarMonitor = MonitorLayout.At(Monitors, p);
        Hover = null;
        AreaChanged();
        Notify();
        AreaChosen();
    }

    /// <summary>Abre o painel de cores com o pixel sob o mouse.</summary>
    public void OpenPalette(PixelPoint p)
    {
        if (Sampling || _pressed is not null || IsEditing || Annotations.IsDragging) return;
        ClosePalette();
        PointerMove(p);
        if (Screen.ColorAt(Cursor) is not { } color) return;
        (Palette, PaletteAt) = (color, p);
        Notify();
    }

    /// <param name="pick">Recebe a cor escolhida.</param>
    /// <param name="press">Onde o botão do conta-gotas foi pressionado. Arrastar a partir dali escolhe ao soltar.</param>
    public void BeginSampling(Action<PixelColor> pick, PixelPoint? press = null)
    {
        if (Selection is not { } area || IsEditing || Annotations.IsDragging) return;
        ClosePalette();
        _flat = Annotations.Visible.IsEmpty ? null : Flatten?.Invoke(area);
        (_sample, _samplePress, _sampleReady) = (pick, press, false);
        Notify();
    }

    /// <returns>false se o conta-gotas não estava ativo.</returns>
    public bool EndSampling(PixelColor? color = null)
    {
        if (_sample is not { } pick) return false;
        (_sample, _samplePress, _sampleReady, _flat) = (null, null, false, null);
        if (color is { } c) pick(c);
        Notify();
        return true;
    }

    /// <summary>Cor que o usuário vê no ponto: com o conta-gotas, as anotações contam.</summary>
    public PixelColor? ColorAt(PixelPoint p) =>
        _flat is { } flat && Selection is { } s && s.Contains(p) ? flat[p.X - s.X, p.Y - s.Y] : Screen.ColorAt(p);

    /// <returns>false se ele já estava fechado.</returns>
    public bool ClosePalette()
    {
        if (Palette is null) return false;
        Palette = null;
        Notify();
        return true;
    }

    private void AreaChosen()
    {
        if (IsTextCapture && Selection is not null) TextAreaChosen?.Invoke();
        if (IsTranslateCapture && Selection is not null && _translated is null) RequestTranslation();
    }

    /// <summary>Cancela um arrasto em andamento. Retorna false se não havia nenhum.</summary>
    public bool CancelPointer()
    {
        if (_pressed is null && !IsEditing && !Annotations.IsDragging && _areaStart is null) return false;
        _pressed = null;
        (_areaStart, Review.Draft) = (null, null);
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
        if (EndSampling() || ClosePalette() || CancelPointer()) return true;
        if (Text is { HasSelection: true }) Text.Clear();
        else if (TextMode || ReviewMode) LeaveModes();
        else if (!Annotations.Escape())
        {
            if (TranslationOpen)
            {
                CloseTranslation();
                return true;
            }
            if (!View.IsZoomed) return false;
            View.Reset();
        }
        Notify();
        return true;
    }

    /// <summary>Aplica uma ação às anotações e atualiza a tela.</summary>
    public void Edit(Action<AnnotationEditor> action)
    {
        var before = Hiding();
        action(Annotations);
        if (Annotations.Tool is not null) LeaveModes();
        else if (!before.SequenceEqual(Hiding())) RefreshText(); // o que está oculto não pode ser lido
        Notify();
    }

    public void ToggleTextMode()
    {
        if (Selection is null) return;
        if (TextMode) LeaveModes();
        else
        {
            LeaveModes();
            Annotations.SelectTool(null);
            TextMode = true;
            RefreshText();
        }
        Notify();
    }

    /// <summary>Procura e oculta os dados sensíveis, ou volta à revisão se a área já foi analisada.</summary>
    public void ToggleReviewMode()
    {
        if (Selection is null) return;
        if (ReviewMode) LeaveModes();
        else
        {
            LeaveModes();
            Annotations.SelectTool(null);
            ReviewMode = true;
            if (_scanned != Selection) Rescan();
        }
        Notify();
    }

    /// <summary>Traduz a área ou, no modo Texto, o trecho selecionado. Sem nada novo para traduzir, abre ou fecha o painel.</summary>
    public void ToggleTranslation()
    {
        if (Selection is null) return;
        if (Text is { HasSelection: true } || !TranslationOpen && _translated != Selection) RequestTranslation();
        else if (TranslationOpen) CloseTranslation();
        else
        {
            TranslationOpen = true;
            Notify();
        }
    }

    public void RequestTranslation()
    {
        if (Selection is null) return;
        _translated = Selection;
        TranslationOpen = true;
        Translation = TranslationState.Reading;
        Notify();
        TranslationNeeded?.Invoke();
    }

    public void SetTranslation(TranslationState state)
    {
        Translation = state;
        Notify();
    }

    /// <summary>Fecha o painel; a tradução já desenhada continua na imagem.</summary>
    public void CloseTranslation()
    {
        TranslationOpen = false;
        if (Translation.Phase != TranslationPhase.Done) _translated = null; // abrir de novo tenta de novo
        TranslationClosed?.Invoke();
        Notify();
    }

    /// <summary>Põe as traduções embaixo de tudo: setas e tarjas do usuário continuam visíveis.</summary>
    public void PutTranslations(IReadOnlyList<TranslationAnnotation> items, bool replaceAll) => Edit(e => e.Apply(all =>
        all.RemoveAll(a => a is TranslationAnnotation old && (replaceAll || items.Any(i => Overlap(i.CoverBounds, old.CoverBounds)))).InsertRange(0, items)));

    private static bool Overlap(RectD a, RectD b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    private List<Annotation> Hiding() => [.. Annotations.Visible.Where(a => a.Kind.IsRedaction())];

    public void EndScan()
    {
        IsScanning = false;
        Notify();
    }

    private void Rescan()
    {
        _scanned = Selection;
        Review.Restart();
        IsScanning = true;
        ScanNeeded?.Invoke();
    }

    private void AreaChanged()
    {
        RefreshText();
        if (Selection is not null && _scanned is not null && _scanned != Selection) Rescan();
    }

    /// <summary>Detecção cujo botão de remover está sob o ponto.</summary>
    private Annotation? RemoveButtonAt(PointD p) => ReviewMode
        ? Review.Hidden.LastOrDefault(a => p.DistanceTo(new(a.Bounds.Right, a.Bounds.Top)) <= (RemoveRadiusDip + 2) * ReachAtCursor)
        : null;

    private void PressReview(PixelPoint p)
    {
        if (RemoveButtonAt(Center(p)) is { } a) Review.Remove(a.Id);
        else if (Selection!.Value.Contains(p)) _areaStart = Center(p);
    }

    private void ReleaseReview()
    {
        if (_areaStart is not { } start) return;
        if (Review.Draft is not { } area) Review.AddWordAt(start, ScaleAtCursor);
        else if (area.Width >= 1 && area.Height >= 1) Review.AddArea(area, ScaleAtCursor);
        (_areaStart, Review.Draft) = (null, null);
    }

    private RectD Clip(RectD r)
    {
        var s = Selection!.Value;
        return new(Math.Clamp(r.Left, s.X, s.Right), Math.Clamp(r.Top, s.Y, s.Bottom), Math.Clamp(r.Right, s.X, s.Right), Math.Clamp(r.Bottom, s.Y, s.Bottom));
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
    public void LeaveModes() => (TextMode, Text, _selectingText, ReviewMode) = (false, null, false, false);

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
        if (Selection is null || IsEditing || Palette is not null) return;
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
        if (!TextMode && !ReviewMode && Annotations.Nudge(dx, dy)) { Notify(); return; }
        _editor.Nudge(dx, dy);
        AreaChanged();
        Notify();
    }

    public void NudgeSize(int dx, int dy) { _editor.NudgeSize(dx, dy); AreaChanged(); Notify(); }

    public void SetError(string? message) { Error = message; Notify(); }

    public CursorShape CursorShape
    {
        get
        {
            if (Selection is not { } selection || Sampling) return CursorShape.Cross;
            var p = Center(Cursor);
            if (RemoveButtonAt(p) is not null) return CursorShape.Hand;
            if (!TextMode && !ReviewMode && Annotations.HandleAt(p, ReachAtCursor) is { } i) return ShapeOf(Annotations.Selected!, i);
            var handle = SelectionHandleAt(Cursor);
            if (handle is not (SelectionHandle.None or SelectionHandle.Move)) return ShapeOf(handle);
            if (TextMode) return selection.Contains(Cursor) ? CursorShape.Text : CursorShape.Cross;
            if (ReviewMode) return CursorShape.Cross;
            if (Annotations.Tool == ToolKind.ObjectEraser) return selection.Contains(Cursor) && (Annotations.IsDragging || Annotations.ObjectAt(p, ReachAtCursor) is not null) ? CursorShape.Hand : CursorShape.Cross;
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
