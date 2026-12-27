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
    public static string OverlayHint => Get();
    public static string PngFiles => Get();
    public static string JpegFiles => Get();
}
