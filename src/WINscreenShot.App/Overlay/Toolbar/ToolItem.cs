using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Annotations;

namespace WINscreenShot.App.Overlay.Toolbar;

/// <summary>O que o botão faz: desenhar, ler texto, ocultar dados sensíveis ou traduzir.</summary>
public enum ToolMode { Draw, Text, Review, Translate }

/// <summary>Um botão de ferramenta. Kind nulo é o modo de seleção.</summary>
public sealed partial class ToolItem(ToolKind? kind, string name, Key key, string icon, string? note = null, ToolMode mode = ToolMode.Draw) : ObservableObject
{
    [ObservableProperty]
    private bool _isActive;

    public ToolKind? Kind => kind;
    public ToolMode Mode => mode;
    public Key Key => key;
    public string Tip => note is null ? $"{name} ({key})" : $"{name} ({key})\n{note}";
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
        new(ToolKind.Highlighter, Texts.ToolHighlighter, Key.M, "M6,9 L11,2.5 L13.5,4.5 L8.5,11 Z M6,9 L5,12 L8.5,11 M2,14 H14", Texts.NoteHighlighter),
        new(ToolKind.Text, Texts.ToolText, Key.T, "M3,5 V3 H13 V5 M8,3 V13 M6,13 H10"),
        new(ToolKind.Step, Texts.ToolStep, Key.N, "M2,8 A6,6 0 1 1 14,8 A6,6 0 1 1 2,8 Z M6.6,6.4 L8.3,5 V11"),
        new(ToolKind.ObjectEraser, Texts.ToolObjectEraser, Key.W, "M6,13.5 L2.5,10 L9.5,3 L13.5,7 L7,13.5 H13.5 M5.8,6.7 L9.8,10.7", Texts.NoteObjectEraser),
        new(ToolKind.Blur, Texts.ToolBlur, Key.D, "M8,2 C8,2 3.5,7 3.5,10 A4.5,4.5 0 0 0 12.5,10 C12.5,7 8,2 8,2 Z", Texts.NoteReversible),
        new(ToolKind.Mosaic, Texts.ToolMosaic, Key.Q, "M2.5,2.5 H13.5 V13.5 H2.5 Z M8,2.5 V13.5 M2.5,8 H13.5", Texts.NoteReversible),
        new(ToolKind.Bar, Texts.ToolBar, Key.B, "M2,5 H14 V11 H2 Z M4,7 H12 M4,9 H12", Texts.NoteSafe),
        new(ToolKind.Eraser, Texts.ToolEraser, Key.X, "M5,14 L2,11 L7.5,5.5 L10.5,8.5 L5,14 H11 M4.7,8.3 L7.7,11.3 M12,1.5 V5.5 M10,3.5 H14 M14,8 V10 M13,9 H15", Texts.NoteEraser),
        new(null, Texts.ToolSensitive, Key.H, "M8,1.8 L13.5,3.8 V8 C13.5,11.2 11.2,13.3 8,14.3 C4.8,13.3 2.5,11.2 2.5,8 V3.8 Z M5.5,8 L7.4,9.9 L10.7,6.3", Texts.NoteSensitive, ToolMode.Review),
        new(null, Texts.ToolReadText, Key.O, "M2,5 V2 H5 M11,2 H14 V5 M14,11 V14 H11 M5,14 H2 V11 M5,6 H11 M5,8.2 H11 M5,10.4 H9", Texts.NoteReadText, ToolMode.Text),
        new(null, Texts.ToolTranslate, Key.G, "M1.5,3.5 H9 M5.2,2 V3.5 M7.6,3.5 C7,6.5 4.6,8.8 2,10 M3.2,5.6 C4.2,7.6 5.8,9 7.4,9.8 M7.6,14 L11,6 L14.4,14 M8.8,11.4 H13.2", Texts.NoteTranslate, ToolMode.Translate),
    ];
}
