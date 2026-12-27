using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Overlay;
using MediaColor = System.Windows.Media.Color;

namespace WINscreenShot.App.Palette;

public sealed partial class Swatch(PixelColor color, string tip) : ObservableObject
{
    [ObservableProperty] private bool _isSelected;

    public PixelColor Color => color;
    public string Tip => tip;
    public Brush Brush { get; } = new SolidColorBrush(MediaColor.FromRgb(color.R, color.G, color.B));
}

public sealed record FormatRow(ColorFormat Format, string Name, string Value, bool IsDefault, string? Note);

/// <summary>Painel do botão do meio: a cor sob o mouse, as últimas copiadas e todos os formatos da escolhida.</summary>
public sealed partial class ColorPanelViewModel(OverlaySession session, ColorHistory history, Action<PixelColor, ColorFormat> copy) : ObservableObject
{
    private PixelColor? _shown;

    [ObservableProperty] private Swatch? _current;
    [ObservableProperty] private IReadOnlyList<Swatch> _recent = [];
    [ObservableProperty] private IReadOnlyList<FormatRow> _formats = [];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _hasRecent;

    public bool IsEmpty => !HasRecent;

    public void Refresh()
    {
        if (session.Palette == _shown) return;
        _shown = session.Palette;
        if (_shown is not { } color) return;
        Recent = [.. history.Items.Select(c => new Swatch(c, c.ToString()))];
        HasRecent = Recent.Count > 0;
        Select(Current = new Swatch(color, Texts.ColorUnderMouse));
    }

    /// <summary>Ctrl+C com o painel aberto: a cor escolhida, no formato padrão.</summary>
    public void CopyDefault()
    {
        if (Selected is { } s) copy(s.Color, session.ColorFormat);
    }

    private Swatch? Selected => Recent.Prepend(Current).FirstOrDefault(s => s is { IsSelected: true });

    [RelayCommand]
    private void Select(Swatch swatch)
    {
        foreach (var s in Recent.Append(Current!)) s.IsSelected = s == swatch;
        Formats = [.. ColorFormats.All.Select(f => new FormatRow(f.Value, f.Name, ColorText.Format(swatch.Color, f.Value), f.Value == session.ColorFormat,
            ColorText.IsExact(swatch.Color, f.Value) ? null : Texts.ColorNearest))];
    }

    [RelayCommand] private void Copy(FormatRow row) => copy(Selected!.Color, row.Format);
    [RelayCommand] private void Close() => session.ClosePalette();
}
