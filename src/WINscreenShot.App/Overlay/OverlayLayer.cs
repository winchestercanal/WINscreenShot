using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Imaging;
using WINscreenShot.Imaging.Redaction;

namespace WINscreenShot.App.Overlay;

/// <summary>Desenha escurecimento, destaque, seleção, medidas e lupa de um monitor.</summary>
public sealed class OverlayLayer : FrameworkElement
{
    private const int LensRadius = 8, LensPixels = LensRadius * 2 + 1;
    private const double LensZoom = 8, LensSize = LensPixels * LensZoom, LensGap = 20, Padding = 8, WideLens = 204;

    private static readonly Brush Dim = Frozen(Color.FromArgb(120, 0, 0, 0));
    private static readonly Brush Panel = Frozen(Color.FromArgb(235, 32, 32, 32));
    private static readonly Brush ErrorPanel = Frozen(Color.FromArgb(245, 153, 27, 27));
    private static readonly Brush TipBrush = Frozen(Color.FromRgb(190, 190, 190));
    private static readonly Brush TextHint = Frozen(Color.FromArgb(38, 0, 120, 215));
    private static readonly Pen PanelBorder = FrozenPen(Color.FromArgb(90, 255, 255, 255), 1);
    private static readonly Pen RemoveBorder = FrozenPen(Colors.White, 1);
    private static readonly Pen RemoveMark = FrozenPen(Colors.White, 1.4);
    private static readonly Pen LensMark = FrozenPen(Colors.White, 1);
    private static readonly Pen LensMarkShadow = FrozenPen(Colors.Black, 3);
    private static readonly Typeface TextFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private readonly WriteableBitmap _lens = new(LensPixels, LensPixels, 96, 96, PixelFormats.Bgr32, null);
    private readonly byte[] _lensData = new byte[LensPixels * LensPixels * 4];
    private OverlaySession? _session;
    private MonitorInfo? _monitor;
    private RedactionLayer? _redactions;
    private ViewState _drawn;
    private double _scale = 1;

    /// <summary>Só o que afeta este monitor; evita redesenhar os outros a cada movimento do mouse.</summary>
    private readonly record struct ViewState(PixelRect? Highlight, PixelRect? Selection, PixelPoint? Cursor, string? Size, bool Editing, string? Error,
        ImmutableList<Annotation>? Annotations, Annotation? Selected,
        MonitorInfo View, TextSelection? Text, (int, int)? TextSpan, bool Review, RectD? Draft);

    public OverlayLayer()
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
    }

    public double Scale
    {
        set { _scale = value; InvalidateVisual(); }
    }

    public void Attach(OverlaySession session, RedactionLayer redactions, MonitorInfo monitor)
    {
        _session = session;
        _redactions = redactions;
        _monitor = monitor;
        _drawn = default;
        InvalidateVisual();
    }

    public void Detach()
    {
        _session = null;
        _redactions = null;
        InvalidateVisual();
    }

    public void Refresh()
    {
        if (_session is not null && CurrentState() != _drawn) InvalidateVisual();
    }

    private ViewState CurrentState()
    {
        var s = _session!;
        PixelRect? Local(PixelRect? r) => r is { } v && v.Intersect(_monitor!.Bounds) is { IsEmpty: false } ? v : null;
        var selection = Local(s.Selection);
        return new(Local(s.Hover), selection,
            s.ShowMagnifier && MonitorLayout.At(s.Monitors, s.Cursor) == _monitor ? s.Cursor : null,
            selection is { } r && MonitorLayout.At(s.Monitors, new(r.X, r.Y)) == _monitor ? $"{r.Width} × {r.Height}" + (s.View.IsZoomed && s.View.Monitor == _monitor ? $"  ·  {s.View.Zoom * 100:0}%" : "") : null,
            s.IsEditing, s.Error, selection is null ? null : s.Annotations.Visible, s.Annotations.Text is null && !s.TextMode && !s.ReviewMode ? s.Annotations.Selected : null,
            s.View.For(_monitor!, _scale), s.Text, s.Text?.Span, s.ReviewMode, s.Review.Draft);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_session is null || _monitor is null) return;
        _drawn = CurrentState();
        var view = _drawn.View;
        var full = new DipRect(0, 0, _monitor.Bounds.Width / _scale, _monitor.Bounds.Height / _scale);
        var accent = Frozen(SystemColors.AccentColor);

        DrawDim(dc, full, (_drawn.Selection ?? _drawn.Highlight)?.Intersect(_monitor.Bounds) is { } hole ? view.ToDip(hole) : null);
        if (_drawn.Highlight is { } h) DrawFrame(dc, view.ToDip(h.Intersect(_monitor.Bounds)), accent, 3, inside: true);
        if (_drawn.Selection is { } sel)
        {
            var r = view.ToDip(sel);
            DrawAnnotations(dc, r, view);
            if (_drawn.Text is { } text) DrawText(dc, text, view);
            if (_drawn.Review) DrawReview(dc, view, accent);
            DrawFrame(dc, r, accent, 1, inside: false);
            if (!_drawn.Editing) DrawHandles(dc, r, accent);
            if (_drawn.Selected is { } selected && !_drawn.Editing) DrawObjectHandles(dc, selected, accent, view);
            if (_drawn.Size is { } size) DrawLabels(dc, r, full, size);
        }
        if (_drawn.Cursor is { } c) DrawLens(dc, view, full, c);
    }

    private static void DrawDim(DrawingContext dc, DipRect full, DipRect? hole)
    {
        if (hole is not { } h) { Fill(dc, Dim, 0, 0, full.Width, full.Height); return; }
        Fill(dc, Dim, 0, 0, full.Width, h.Y);
        Fill(dc, Dim, 0, h.Bottom, full.Width, full.Height);
        Fill(dc, Dim, 0, h.Y, h.X, h.Bottom);
        Fill(dc, Dim, h.Right, h.Y, full.Width, h.Bottom);
    }

    private static void Fill(DrawingContext dc, Brush brush, double l, double t, double r, double b)
    {
        if (r > l && b > t) dc.DrawRectangle(brush, null, new Rect(l, t, r - l, b - t));
    }

    /// <summary>Quatro retângulos em pixels inteiros: borda nítida em qualquer escala.</summary>
    private void DrawFrame(DrawingContext dc, DipRect r, Brush brush, int thickness, bool inside)
    {
        double w = Math.Max(1, Math.Round(thickness * _scale)) / _scale, o = inside ? 0 : w;
        double l = r.X - o, t = r.Y - o, right = r.Right + o, b = r.Bottom + o;
        Fill(dc, brush, l, t, right, t + w);
        Fill(dc, brush, l, b - w, right, b);
        Fill(dc, brush, l, t, l + w, b);
        Fill(dc, brush, right - w, t, right, b);
    }

    private static void DrawHandles(DrawingContext dc, DipRect r, Brush accent)
    {
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        var border = new Pen(accent, 1.5);
        foreach (var p in new Point[] { new(r.X, r.Y), new(cx, r.Y), new(r.Right, r.Y), new(r.X, cy), new(r.Right, cy), new(r.X, r.Bottom), new(cx, r.Bottom), new(r.Right, r.Bottom) })
            dc.DrawEllipse(Brushes.White, border, p, 4, 4);
    }

    /// <summary>Recortadas na seleção, como sairão na imagem. As alças ficam por cima, sem recorte.</summary>
    private void DrawAnnotations(DrawingContext dc, DipRect clip, MonitorInfo view)
    {
        if (_drawn.Annotations is not { IsEmpty: false } items) return;
        dc.PushClip(new RectangleGeometry(new Rect(clip.X, clip.Y, clip.Width, clip.Height)));
        dc.PushTransform(new MatrixTransform(1 / view.Scale, 0, 0, 1 / view.Scale, -view.Bounds.X / view.Scale, -view.Bounds.Y / view.Scale));
        AnnotationRenderer.Draw(dc, items, _redactions!.Update(items, _session!.Annotations.IsDragging));
        dc.Pop();
        dc.Pop();
    }

    /// <summary>As linhas reconhecidas ficam levemente marcadas; as selecionadas, com a cor de seleção do Windows.</summary>
    private static void DrawText(DrawingContext dc, TextSelection text, MonitorInfo view)
    {
        foreach (var line in text.Result.Lines) dc.DrawRoundedRectangle(TextHint, null, Local(line.Bounds.Inflate(2), view), 2, 2);
        var highlight = new SolidColorBrush(SystemColors.HighlightColor) { Opacity = 0.4 };
        foreach (var area in text.SelectedAreas) dc.DrawRectangle(highlight, null, Local(area.Inflate(2), view));
    }

    /// <summary>Contorno e botão de remover em cada dado ocultado.</summary>
    private void DrawReview(DrawingContext dc, MonitorInfo view, Brush accent)
    {
        var border = new Pen(accent, 1);
        var hidden = _drawn.Annotations!.Where(a => a.Source is not null).ToList();
        foreach (var a in hidden) dc.DrawRectangle(null, border, Local(a.Bounds, view));
        if (_drawn.Draft is { } draft) dc.DrawRectangle(TextHint, border, Local(draft, view));
        const double size = 2.8;
        foreach (var a in hidden)
        {
            var c = Local(new PointD(a.Bounds.Right, a.Bounds.Top), view);
            dc.DrawEllipse(ErrorPanel, RemoveBorder, c, OverlaySession.RemoveRadiusDip - 1, OverlaySession.RemoveRadiusDip - 1);
            dc.DrawLine(RemoveMark, new(c.X - size, c.Y - size), new(c.X + size, c.Y + size));
            dc.DrawLine(RemoveMark, new(c.X - size, c.Y + size), new(c.X + size, c.Y - size));
        }
    }

    private static Point Local(PointD p, MonitorInfo view) => new((p.X - view.Bounds.X) / view.Scale, (p.Y - view.Bounds.Y) / view.Scale);

    private static Rect Local(RectD r, MonitorInfo view) => new(Local(new PointD(r.Left, r.Top), view), Local(new PointD(r.Right, r.Bottom), view));

    private void DrawObjectHandles(DrawingContext dc, Annotation a, Brush accent, MonitorInfo view)
    {
        if (a is not LineAnnotation)
        {
            var outline = new Pen(accent, 1) { DashStyle = new DashStyle([3, 3], 0) };
            dc.DrawRectangle(null, outline, Local(a.Bounds, view));
        }
        var border = new Pen(accent, 1.5);
        foreach (var h in a.Handles)
        {
            var p = Local(h, view);
            dc.DrawRectangle(Brushes.White, border, new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
        }
    }

    private void DrawLabels(DrawingContext dc, DipRect r, DipRect full, string size)
    {
        var label = DrawPill(dc, Text(size), r.X, r.Y - 34, full, Panel);
        if (_drawn.Error is { } error) DrawPill(dc, Text(error), r.X, label.Bottom + 8, full, ErrorPanel);
    }

    private static Rect DrawPill(DrawingContext dc, FormattedText text, double x, double y, DipRect full, Brush background)
    {
        double w = text.Width + Padding * 2, h = text.Height + Padding;
        var box = new Rect(Math.Clamp(x, 4, Math.Max(4, full.Width - w - 4)), Math.Clamp(y, 4, Math.Max(4, full.Height - h - 4)), w, h);
        dc.DrawRoundedRectangle(background, PanelBorder, box, 5, 5);
        dc.DrawText(text, new Point(box.X + Padding, box.Y + Padding / 2));
        return box;
    }

    private void DrawLens(DrawingContext dc, MonitorInfo view, DipRect full, PixelPoint cursor)
    {
        UpdateLens(cursor);
        var color = _session!.ColorAt(cursor);
        var format = _session.Sampling ? ColorFormat.Hex : _session.ColorFormat;
        var position = Text($"{cursor.X}, {cursor.Y}");
        var hex = Text(color is { } shown ? ColorText.Format(shown, format) : "");
        var tips = Text(_session.Sampling ? Texts.LensSampleTips : _session.IsTextCapture ? Texts.LensTextTips : _session.IsTranslateCapture ? Texts.LensTranslateTips : _session.LeftClick == ClickAction.CopyColor ? Texts.LensTips : Texts.LensTipsWindow, 11);
        tips.SetForegroundBrush(TipBrush);
        double textHeight = position.Height + hex.Height + tips.Height + Padding * 2, w = format == ColorFormat.Hex ? LensSize : WideLens, h = LensSize + textHeight; // largura fixa: o texto muda a cada pixel
        var (x, y) = view.ToDip(cursor);
        double left = x + LensGap + w > full.Width ? x - LensGap - w : x + LensGap;
        double top = y + LensGap + h > full.Height ? y - LensGap - h : y + LensGap;
        left = Snap(Math.Max(4, left));
        top = Snap(Math.Max(4, top));

        var box = new Rect(left, top, w, h);
        dc.PushClip(new RectangleGeometry(box, 6, 6));
        dc.DrawRectangle(Panel, null, box);
        double lens = Snap(left + (w - LensSize) / 2);
        dc.DrawImage(_lens, new Rect(lens, top, LensSize, LensSize));
        dc.Pop();
        dc.DrawRoundedRectangle(null, PanelBorder, box, 6, 6);
        var center = new Rect(lens + LensRadius * LensZoom, top + LensRadius * LensZoom, LensZoom, LensZoom);
        dc.DrawRectangle(null, LensMarkShadow, center);
        dc.DrawRectangle(null, LensMark, center);

        double textTop = top + LensSize + Padding / 2;
        dc.DrawText(position, new Point(left + Padding, textTop));
        double hexTop = textTop + position.Height + Padding / 2;
        if (color is { } c)
        {
            dc.DrawRectangle(Frozen(Color.FromRgb(c.R, c.G, c.B)), PanelBorder, new Rect(left + Padding, hexTop + 2, 12, 12));
            dc.DrawText(hex, new Point(left + Padding + 18, hexTop));
        }
        dc.DrawText(tips, new Point(left + Padding, hexTop + hex.Height + Padding / 2));
    }

    private void UpdateLens(PixelPoint cursor)
    {
        int i = 0;
        for (int y = -LensRadius; y <= LensRadius; y++)
            for (int x = -LensRadius; x <= LensRadius; x++, i += 4)
            {
                var c = _session!.ColorAt(new(cursor.X + x, cursor.Y + y)) ?? default;
                (_lensData[i], _lensData[i + 1], _lensData[i + 2]) = (c.B, c.G, c.R);
            }
        _lens.WritePixels(new Int32Rect(0, 0, LensPixels, LensPixels), _lensData, LensPixels * 4, 0);
    }

    private double Snap(double dip) => Math.Round(dip * _scale) / _scale;

    private FormattedText Text(string text, double size = 13) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, TextFace, size, Brushes.White, _scale);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color, double thickness)
    {
        var pen = new Pen(Frozen(color), thickness);
        pen.Freeze();
        return pen;
    }
}
