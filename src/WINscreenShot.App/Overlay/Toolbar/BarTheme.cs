using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Overlay.Toolbar;

/// <summary>Cores dos painéis do overlay, no tema claro ou escuro.</summary>
public static class BarTheme
{
    /// <summary>Escolha do usuário nas configurações.</summary>
    public static AppTheme Choice { get; set; }

    private static bool IsWindowsLight
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not 0;
        }
    }

    private static bool IsLight => Choice == AppTheme.System ? IsWindowsLight : Choice == AppTheme.Light;

    /// <summary>O fundo translúcido segue o tema do Windows. Se o do app for outro, o texto sumiria sobre ele: aí o fundo é sólido.</summary>
    public static void KeepReadable(Window window)
    {
        if (IsLight != IsWindowsLight) window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ApplicationBackgroundBrush");
    }

    public static void Apply(ResourceDictionary resources)
    {
        bool light = IsLight;
        Set("BarBackground", light ? 0xFFF9F9F9 : 0xFF2C2C2C);
        Set("BarText", light ? 0xFF1B1B1B : 0xFFFFFFFF);
        Set("BarBorder", light ? 0xFFD0D0D0 : 0xFF4A4A4A);
        Set("BarHover", light ? 0xFFE6E6E6 : 0xFF404040);
        var accent = light ? SystemColors.AccentColorDark1 : SystemColors.AccentColorLight2;
        Set("BarAccent", (uint)(0xFF << 24 | accent.R << 16 | accent.G << 8 | accent.B));
        Set("BarAccentText", light ? 0xFFFFFFFF : 0xFF000000);

        void Set(string name, uint argb)
        {
            var brush = new SolidColorBrush(Color.FromRgb((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));
            brush.Freeze();
            resources[name] = brush;
        }
    }
}
