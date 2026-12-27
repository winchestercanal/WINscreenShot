using System.Collections;
using System.Drawing;
using System.Globalization;
using System.Resources;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Core.Colors;

public enum ColorFormat { Hex, Rgb, Hsl, Hsv, Hcl, Cmyk, Web, Name }

/// <summary>Escreve uma cor nos formatos que o usuário pode copiar.</summary>
public static class ColorText
{
    private static readonly Lazy<(string Name, Lab Lab)[]> WebColors = new(LoadWebColors);
    private static readonly Lazy<(string Name, Lab Lab)[]> CommonNames = new(LoadCommonNames);

    public static string Format(PixelColor c, ColorFormat format) => format switch
    {
        ColorFormat.Rgb => $"rgb({c.R}, {c.G}, {c.B})",
        ColorFormat.Hsl => Hsl(c),
        ColorFormat.Hsv => Hsv(c),
        ColorFormat.Hcl => Lch(c),
        ColorFormat.Cmyk => Cmyk(c),
        ColorFormat.Web => Nearest(WebColors.Value, c),
        ColorFormat.Name => Nearest(CommonNames.Value, c),
        _ => c.ToString(),
    };

    /// <summary>Web e nome só existem para algumas cores: nas outras, o resultado é a mais parecida.</summary>
    public static bool IsExact(PixelColor c, ColorFormat format) => format switch
    {
        ColorFormat.Web => Distance(WebColors.Value, c) < 1e-9,
        ColorFormat.Name => Distance(CommonNames.Value, c) < 1e-9,
        _ => true,
    };

    private static (double Hue, double Max, double Min) Hue(PixelColor c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double hue = d == 0 ? 0 : max == r ? (g - b) / d : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        return ((hue * 60 + 360) % 360, max, min);
    }

    private static string Hsl(PixelColor c)
    {
        var (hue, max, min) = Hue(c);
        double light = (max + min) / 2, saturation = max == min ? 0 : (max - min) / (1 - Math.Abs(2 * light - 1));
        return $"hsl({Degrees(hue)}, {Percent(saturation)}, {Percent(light)})";
    }

    private static string Hsv(PixelColor c)
    {
        var (hue, max, min) = Hue(c);
        return $"hsv({Degrees(hue)}, {Percent(max == 0 ? 0 : (max - min) / max)}, {Percent(max)})";
    }

    /// <summary>Conversão direta, sem perfil de impressão: a gráfica pode usar outros valores.</summary>
    private static string Cmyk(PixelColor c)
    {
        double k = 1 - Math.Max(c.R, Math.Max(c.G, c.B)) / 255.0;
        double Ink(byte v) => k == 1 ? 0 : (1 - v / 255.0 - k) / (1 - k);
        return $"cmyk({Percent(Ink(c.R))}, {Percent(Ink(c.G))}, {Percent(Ink(c.B))}, {Percent(k)})";
    }

    /// <summary>Matiz, croma e luminosidade do CIELAB (D50), escritos como o CSS espera.</summary>
    private static string Lch(PixelColor c)
    {
        double r = Linear(c.R), g = Linear(c.G), b = Linear(c.B);
        // sRGB para XYZ já adaptado a D50 (Bradford), dividido pelo branco de referência.
        double x = F((0.4360747 * r + 0.3850649 * g + 0.1430804 * b) / 0.9642200);
        double y = F(0.2225045 * r + 0.7168786 * g + 0.0606169 * b);
        double z = F((0.0139322 * r + 0.0971045 * g + 0.7141733 * b) / 0.8252100);
        double light = 116 * y - 16, a = 500 * (x - y), v = 200 * (y - z), chroma = Math.Sqrt(a * a + v * v);
        double hue = chroma < 0.05 ? 0 : (Math.Atan2(v, a) * 180 / Math.PI + 360) % 360;
        return string.Create(CultureInfo.InvariantCulture, $"lch({Math.Abs(light):0.#}% {(chroma < 0.05 ? 0 : chroma):0.#} {hue:0.#})");

        static double F(double t) => t > 216.0 / 24389 ? Math.Cbrt(t) : (24389.0 / 27 * t + 16) / 116;
    }

    private static int Degrees(double hue) => (int)Math.Round(hue) % 360;
    private static string Percent(double v) => $"{Math.Round(v * 100):0}%";

    private static double Linear(byte v)
    {
        double s = v / 255.0;
        return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
    }

    /// <summary>OKLab: distâncias parecidas com as que o olho percebe.</summary>
    private readonly record struct Lab(double L, double A, double B)
    {
        public static Lab From(int rgb)
        {
            double r = Linear((byte)(rgb >> 16)), g = Linear((byte)(rgb >> 8)), b = Linear((byte)rgb);
            double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            return new(0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
        }

        /// <summary>O tom pesa mais que a claridade: um azul escuro ainda é azul.</summary>
        public double To(Lab o) => (L - o.L) * (L - o.L) + 4 * ((A - o.A) * (A - o.A) + (B - o.B) * (B - o.B));
    }

    private static Lab From(PixelColor c) => Lab.From(c.R << 16 | c.G << 8 | c.B);
    private static string Nearest((string Name, Lab Lab)[] all, PixelColor c) => all.MinBy(n => n.Lab.To(From(c))).Name;
    private static double Distance((string Name, Lab Lab)[] all, PixelColor c) => all.Min(n => n.Lab.To(From(c)));

    /// <summary>As cores com nome do CSS são as mesmas do .NET, só que em minúsculas.</summary>
    private static (string, Lab)[] LoadWebColors() =>
        [.. Enum.GetValues<KnownColor>()
            .Where(k => k is >= KnownColor.AliceBlue and <= KnownColor.YellowGreen or KnownColor.RebeccaPurple)
            .Where(k => k is not (KnownColor.Aqua or KnownColor.Fuchsia)) // iguais a cyan e magenta
            .Select(k => (k.ToString().ToLowerInvariant(), Lab.From(Color.FromKnownColor(k).ToArgb() & 0xFFFFFF)))];

    /// <summary>ColorNames.resx: a chave é a cor em hexadecimal e o valor, o nome.</summary>
    private static (string, Lab)[] LoadCommonNames() =>
        [.. new ResourceManager("WINscreenShot.Core.Colors.ColorNames", typeof(ColorText).Assembly)
            .GetResourceSet(CultureInfo.InvariantCulture, true, true)!.Cast<DictionaryEntry>()
            .Select(e => ((string)e.Value!, Lab.From(int.Parse(((string)e.Key)[1..], NumberStyles.HexNumber))))];
}
