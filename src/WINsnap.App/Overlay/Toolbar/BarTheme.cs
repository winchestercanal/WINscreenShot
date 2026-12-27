using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace WINsnap.App.Overlay.Toolbar;

/// <summary>Cores dos painéis do overlay, no tema claro ou escuro do Windows.</summary>
public static class BarTheme
{
    public static void Apply(ResourceDictionary resources)
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        bool light = key?.GetValue("AppsUseLightTheme") is not 0;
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
