using Microsoft.Win32;
using WINscreenShot.Core;

namespace WINscreenShot.App.Services;

/// <summary>Inicialização com o Windows, só para o usuário atual.</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(AppInfo.Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(AppInfo.Name, Command);
            else key.DeleteValue(AppInfo.Name, false);
        }
    }
}
