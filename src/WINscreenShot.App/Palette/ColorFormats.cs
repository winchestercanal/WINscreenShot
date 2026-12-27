using WINscreenShot.App.Resources;
using WINscreenShot.App.Settings;
using WINscreenShot.Core.Colors;

namespace WINscreenShot.App.Palette;

public static class ColorFormats
{
    public static IReadOnlyList<Choice<ColorFormat>> All { get; } =
    [
        new(ColorFormat.Hex, "HEX"), new(ColorFormat.Rgb, "RGB"), new(ColorFormat.Hsl, "HSL"), new(ColorFormat.Hsv, "HSV"),
        new(ColorFormat.Hcl, "HCL"), new(ColorFormat.Cmyk, "CMYK"), new(ColorFormat.Web, Texts.ColorWeb), new(ColorFormat.Name, Texts.ColorName),
    ];
}
