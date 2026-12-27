using Microsoft.Win32;

namespace WINscreenShot.App.Services;

public static class PrintScreenSetting
{
    public const string SettingsUri = "ms-settings:easeofaccess-keyboard";

    /// <summary>No Windows 11 a opção vem ligada; o valor só existe depois que alguém a altera.</summary>
    public static bool IsUsedBySnippingTool()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Keyboard");
        return key?.GetValue("PrintScreenKeyForSnippingEnabled") is not int value || value != 0;
    }
}
