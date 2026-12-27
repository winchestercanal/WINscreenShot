using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WINsnap.App.Resources;
using WINsnap.Core.Annotations;

namespace WINsnap.App.Overlay.Toolbar;

/// <summary>Um botão de ferramenta. Kind nulo é o modo de seleção.</summary>
public sealed partial class ToolItem(ToolKind? kind, string name, Key key, string icon) : ObservableObject
{
    [ObservableProperty]
    private bool _isActive;

    public ToolKind? Kind => kind;
    public Key Key => key;
    public string Tip => $"{name} ({key})";
    public string Name => name;
    public Geometry Icon { get; } = Geometry.Parse(icon);

    public static IReadOnlyList<ToolItem> CreateAll() =>
    [
        new(null, Texts.ToolSelect, Key.V, "M4,2 L4,13 L7,10.2 L9,14.2 L10.8,13.3 L8.9,9.5 L12.8,9.2 Z"),
        new(ToolKind.Arrow, Texts.ToolArrow, Key.A, "M2.5,13.5 L13,3 M6.5,3 L13,3 L13,9.5"),
        new(ToolKind.Line, Texts.ToolLine, Key.L, "M3,13 L13,3"),
        new(ToolKind.Rectangle, Texts.ToolRectangle, Key.R, "M2.5,3.5 H13.5 V12.5 H2.5 Z"),
        new(ToolKind.Ellipse, Texts.ToolEllipse, Key.E, "M2,8 A6,5 0 1 1 14,8 A6,5 0 1 1 2,8 Z"),
        new(ToolKind.Pen, Texts.ToolPen, Key.P, "M2,11 C4,4 6,4 7,8 C8,12 10,12 11,8 C11.7,5.2 13,4.5 14,5"),
        new(ToolKind.Highlighter, Texts.ToolHighlighter, Key.M, "M6,9 L11,2.5 L13.5,4.5 L8.5,11 Z M6,9 L5,12 L8.5,11 M2,14 H14"),
        new(ToolKind.Text, Texts.ToolText, Key.T, "M3,5 V3 H13 V5 M8,3 V13 M6,13 H10"),
        new(ToolKind.Step, Texts.ToolStep, Key.N, "M2,8 A6,6 0 1 1 14,8 A6,6 0 1 1 2,8 Z M6.6,6.4 L8.3,5 V11"),
    ];
}
