using System.Globalization;
using System.Text.RegularExpressions;

namespace WINscreenShot.Core.Settings;

public static partial class FileNaming
{
    /// <summary>Troca {formato de data} pela data e remove caracteres inválidos.</summary>
    public static string Expand(string pattern, DateTime now)
    {
        var name = Token().Replace(pattern, m =>
        {
            try { return now.ToString(m.Groups[1].Value, CultureInfo.InvariantCulture); }
            catch (FormatException) { return ""; }
        });
        name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.');
        return name.Length == 0 ? AppInfo.Name : name;
    }

    /// <summary>Acrescenta (2), (3)... para nunca sobrescrever uma captura.</summary>
    public static string UniquePath(string folder, string name, string extension, Func<string, bool> exists)
    {
        var path = Path.Combine(folder, name + extension);
        for (int i = 2; exists(path); i++) path = Path.Combine(folder, $"{name} ({i}){extension}");
        return path;
    }

    [GeneratedRegex(@"\{([^{}]+)\}")]
    private static partial Regex Token();
}
