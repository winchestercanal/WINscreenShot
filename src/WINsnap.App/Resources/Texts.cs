using System.Resources;
using System.Runtime.CompilerServices;

namespace WINsnap.App.Resources;

/// <summary>Acesso tipado a Texts.resx. Para outro idioma, basta criar Texts.{cultura}.resx.</summary>
public static class Texts
{
    private static readonly ResourceManager Manager = new("WINsnap.App.Resources.Texts", typeof(Texts).Assembly);

    private static string Get([CallerMemberName] string name = "") => Manager.GetString(name) ?? name;

    public static string AlreadyRunning => Get();
    public static string RequiresWindows11 => Get();
    public static string SavedTo => Get();
    public static string HotkeyInUse => Get();
    public static string HotkeyInvalid => Get();
    public static string PrintScreenTaken => Get();
    public static string OpenKeyboardSettings => Get();
    public static string HotkeyTitle => Get();
    public static string HotkeyInstruction => Get();
    public static string Save => Get();
    public static string Cancel => Get();
    public static string MenuCapture => Get();
    public static string MenuChangeHotkey => Get();
    public static string MenuOpenFolder => Get();
    public static string MenuAutoStart => Get();
    public static string MenuExit => Get();
    public static string AutoStartFailed => Get();
    public static string SettingsSaveFailed => Get();
    public static string OpenFolderFailed => Get();
    public static string CaptureFailed => Get();
    public static string CopyFailed => Get();
    public static string SaveFailed => Get();
    public static string UnexpectedError => Get();
    public static string PngFiles => Get();
    public static string JpegFiles => Get();
    public static string ToolSelect => Get();
    public static string ToolArrow => Get();
    public static string ToolLine => Get();
    public static string ToolRectangle => Get();
    public static string ToolEllipse => Get();
    public static string ToolPen => Get();
    public static string ToolHighlighter => Get();
    public static string ToolText => Get();
    public static string ToolStep => Get();
    public static string OptionThickness => Get();
    public static string OptionSize => Get();
    public static string OptionFill => Get();
    public static string OptionBackground => Get();
    public static string OptionHex => Get();
    public static string TipUndo => Get();
    public static string TipRedo => Get();
    public static string TipDelete => Get();
    public static string TipCopy => Get();
    public static string TipSave => Get();
    public static string TipSaveAs => Get();
    public static string TipPin => Get();
    public static string TipCancel => Get();
    public static string PinTip => Get();
    public static string PinCopy => Get();
    public static string PinSave => Get();
    public static string PinClose => Get();
    public static string PinFailed => Get();
    public static string ColorCopied => Get();
    public static string LensTips => Get();
    public static string ToolBlur => Get();
    public static string ToolMosaic => Get();
    public static string ToolBar => Get();
    public static string ToolEraser => Get();
    public static string NoteReversible => Get();
    public static string NoteSafe => Get();
    public static string NoteEraser => Get();
    public static string OptionIntensity => Get();
    public static string OptionBrush => Get();
    public static string OptionBrushSize => Get();
    public static string NoteHighlighter => Get();
}
