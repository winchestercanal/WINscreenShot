using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Imaging;

namespace WINscreenShot.App.Overlay;

/// <summary>Caixa de digitação posicionada exatamente onde o texto será desenhado.</summary>
public sealed class InlineTextEditor : TextBox
{
    /// <summary>Margem interna fixa do TextBox do WPF.</summary>
    private const double InnerMargin = 2;

    private OverlaySession? _session;
    private bool _syncing;

    public InlineTextEditor()
    {
        AcceptsReturn = true;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        FontFamily = AnnotationRenderer.Font;
        FontWeight = AnnotationRenderer.TextWeight;
        Visibility = Visibility.Collapsed;
        MinWidth = 24;
        var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        back.AppendChild(host);
        Template = new ControlTemplate(typeof(TextBox)) { VisualTree = back };
        TextChanged += (_, _) =>
        {
            if (!_syncing) _session?.Edit(a => a.TypeText(Text));
        };
    }

    public void Attach(OverlaySession? session)
    {
        _session = session;
        if (session is null) Visibility = Visibility.Collapsed;
    }

    /// <param name="view">O monitor visto com o zoom atual.</param>
    public void Sync(MonitorInfo monitor, MonitorInfo view)
    {
        double scale = view.Scale;
        if (_session?.Annotations.Text is not { } draft
            || MonitorLayout.At(_session.Monitors, new((int)draft.Position.X, (int)draft.Position.Y)) != monitor)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        double size = draft.Style.Size * draft.Scale, padding = TextAnnotation.PaddingFor(size);
        FontSize = size / scale;
        Background = draft.Style.Fill ? AnnotationRenderer.BrushFor(draft.Style.Color) : AnnotationRenderer.BrushFor(0x808080, 0.15);
        Foreground = CaretBrush = AnnotationRenderer.BrushFor(draft.Style.Fill ? draft.Style.ContrastColor : draft.Style.Color);
        Padding = new Thickness(padding / scale - InnerMargin, padding / scale, padding / scale - InnerMargin, padding / scale);
        SetValue(ScrollViewer.PaddingProperty, Padding);
        Canvas.SetLeft(this, (draft.Position.X - view.Bounds.X) / scale);
        Canvas.SetTop(this, (draft.Position.Y - view.Bounds.Y) / scale);
        if (Visibility == Visibility.Visible) return;

        _syncing = true;
        IsUndoEnabled = false; // zera o desfazer interno entre um texto e outro
        Text = draft.Text;
        IsUndoEnabled = true;
        _syncing = false;
        Visibility = Visibility.Visible;
        UpdateLayout();
        Focus();
        CaretIndex = Text.Length;
    }
}
