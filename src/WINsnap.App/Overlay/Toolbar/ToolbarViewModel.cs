using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINsnap.App.Resources;
using WINsnap.Core.Annotations;
using WINsnap.Core.Overlay;
using WINsnap.Imaging;

namespace WINsnap.App.Overlay.Toolbar;

public sealed record Swatch(int Color, Brush Brush, bool IsActive);

/// <summary>Reflete a sessão na barra e traduz os cliques em ações.</summary>
public sealed partial class ToolbarViewModel : ObservableObject
{
    private readonly OverlaySession _session;
    private readonly Action<OverlayAction> _run;
    private ToolStyle? _style;
    private ToolKind? _kind;

    public ToolbarViewModel(OverlaySession session, Action<OverlayAction> run)
    {
        _session = session;
        _run = run;
        Refresh();
    }

    public IReadOnlyList<ToolItem> Tools { get; } = ToolItem.CreateAll();

    [ObservableProperty] private bool _hasOptions;
    [ObservableProperty] private bool _supportsFill;
    [ObservableProperty] private bool _showStyles = true;
    [ObservableProperty] private bool _canCopyText;
    [ObservableProperty] private string _textStatus = "";
    [ObservableProperty] private string _copyTextLabel = "";
    [ObservableProperty] private bool _supportsColor;
    [ObservableProperty] private bool _supportsSize;
    [ObservableProperty] private bool _supportsBrush;
    [ObservableProperty] private double _minSize = 1;
    [ObservableProperty] private double _maxSize = 200;
    [ObservableProperty] private string _sizeTip = "";
    [ObservableProperty] private string _fillTip = "";
    [ObservableProperty] private IReadOnlyList<Swatch> _swatches = [];

    public double Size
    {
        get => _style?.Size ?? MinSize;
        set => Restyle(s => s with { Size = Math.Round(value) });
    }

    public bool Fill
    {
        get => _style?.Fill ?? false;
        set => Restyle(s => s with { Fill = value });
    }

    public bool Brush
    {
        get => _style?.Brush ?? false;
        set => Restyle(s => s with { Brush = value });
    }

    public double BrushSize
    {
        get => _style?.BrushSize ?? ToolStyle.DefaultBrush;
        set => Restyle(s => s with { BrushSize = Math.Round(value) });
    }

    /// <summary>Cor em hexadecimal; valores inválidos são ignorados.</summary>
    public string Hex
    {
        get => $"#{_style?.Color ?? 0:X6}";
        set
        {
            var text = value.Trim().TrimStart('#');
            if (text.Length == 6 && int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
                Restyle(s => s with { Color = rgb });
            OnPropertyChanged();
        }
    }

    /// <summary>Atualiza a barra a partir da sessão. Barato quando nada mudou.</summary>
    public void Refresh()
    {
        var a = _session.Annotations;
        foreach (var t in Tools) t.IsActive = t.ReadsText == _session.TextMode && t.Kind == a.Tool;
        ShowStyles = !_session.TextMode;
        var text = _session.Text;
        TextStatus = text switch { null => Texts.TextReading, { WordCount: 0 } => Texts.TextNone, _ => string.Format(Texts.TextWords, text.WordCount) };
        CanCopyText = text is { WordCount: > 0 };
        CopyTextLabel = text is { HasSelection: true } ? Texts.CopySelectedText : Texts.CopyAllText;
        DeleteCommand.NotifyCanExecuteChanged();
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();

        var kind = a.StyleKind;
        HasOptions = kind is not null;
        if (kind == _kind && a.CurrentStyle == _style || kind is not { } k) return;
        _kind = k;
        _style = null; // o Slider ajusta o valor ao trocar os limites; isso não é uma escolha do usuário
        (MinSize, MaxSize) = ToolStyle.SizeRange(k);
        SupportsFill = ToolStyle.SupportsFill(k);
        SupportsColor = ToolStyle.SupportsColor(k);
        SupportsSize = ToolStyle.SupportsSize(k);
        SupportsBrush = k.IsRedaction();
        SizeTip = k switch
        {
            ToolKind.Text or ToolKind.Step => Texts.OptionSize,
            ToolKind.Blur or ToolKind.Mosaic => Texts.OptionIntensity,
            _ => Texts.OptionThickness,
        };
        FillTip = k == ToolKind.Text ? Texts.OptionBackground : Texts.OptionFill;
        _style = a.CurrentStyle!;
        Swatches = [.. ToolStyle.Palette.Select(c => new Swatch(c, AnnotationRenderer.BrushFor(c), c == _style.Color))];
        OnPropertyChanged(nameof(Size));
        OnPropertyChanged(nameof(Fill));
        OnPropertyChanged(nameof(Brush));
        OnPropertyChanged(nameof(BrushSize));
        OnPropertyChanged(nameof(Hex));
    }

    /// <returns>false se a tecla não pertence a nenhuma ferramenta.</returns>
    public bool SelectByKey(Key key)
    {
        if (Tools.FirstOrDefault(t => t.Key == key) is not { } tool) return false;
        SelectTool(tool);
        return true;
    }

    /// <summary>Acionar a ferramenta ativa de novo volta ao modo de seleção.</summary>
    [RelayCommand]
    private void SelectTool(ToolItem tool)
    {
        if (tool.ReadsText) { _session.ToggleTextMode(); return; }
        _session.LeaveTextMode();
        _session.Edit(a => a.SelectTool(tool.IsActive ? null : tool.Kind));
    }

    [RelayCommand]
    private void PickColor(Swatch swatch) => Restyle(s => s with { Color = swatch.Color });

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => _session.Edit(a => a.Undo());
    private bool CanUndo() => _session.Annotations.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => _session.Edit(a => a.Redo());
    private bool CanRedo() => _session.Annotations.CanRedo;

    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete() => _session.Edit(a => a.DeleteSelected());
    private bool CanDelete() => _session.Annotations.SelectedId is not null;

    [RelayCommand]
    private void Run(OverlayAction action) => _run(action);

    private void Restyle(Func<ToolStyle, ToolStyle> change)
    {
        if (_style is not { } s) return;
        var next = change(s);
        if (next != s) _session.Edit(a => a.SetStyle(next));
    }
}
