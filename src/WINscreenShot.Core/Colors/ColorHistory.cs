using System.Globalization;
using System.Text.Json;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Core.Colors;

/// <summary>Últimas cores copiadas, da mais nova para a mais antiga. Ficam só neste PC.</summary>
public sealed class ColorHistory(string folder)
{
    public const int Capacity = 24;

    private readonly string _path = Path.Combine(folder, "cores.json");
    private List<PixelColor>? _items;

    public IReadOnlyList<PixelColor> Items => _items ??= Load();

    /// <summary>Repetir uma cor só a traz de volta para o começo.</summary>
    public void Add(PixelColor color)
    {
        _items = [color, .. Items.Where(c => c != color).Take(Capacity - 1)];
        Save();
    }

    public void Clear()
    {
        _items = [];
        Save();
    }

    private void Save()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(_path, JsonSerializer.Serialize(_items!.Select(c => c.ToString())));
    }

    /// <summary>Um arquivo ilegível só faz o histórico recomeçar.</summary>
    private List<PixelColor> Load()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return [.. (JsonSerializer.Deserialize<string[]>(File.ReadAllText(_path)) ?? []).Select(Parse).OfType<PixelColor>().Take(Capacity)];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return []; }
    }

    private static PixelColor? Parse(string? s) =>
        s is { Length: 7 } && s[0] == '#' && int.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)
            ? new((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : null;
}
