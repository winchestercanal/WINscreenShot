using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Core.Imaging;

/// <summary>Imagem BGRA de 8 bits, sem preenchimento entre linhas.</summary>
public sealed class PixelBuffer
{
    public PixelBuffer(int width, int height, byte[]? data = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        int length = checked(width * height * 4);
        if (data is not null && data.Length != length) throw new ArgumentException("Tamanho incompatível.", nameof(data));
        Width = width;
        Height = height;
        Data = data ?? GC.AllocateUninitializedArray<byte>(length);
    }

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * 4;
    public byte[] Data { get; }

    public PixelColor this[int x, int y]
    {
        get
        {
            int i = y * Stride + x * 4;
            return new(Data[i + 2], Data[i + 1], Data[i]);
        }
    }
}

public readonly record struct PixelColor(byte R, byte G, byte B)
{
    public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
}

public sealed record MonitorFrame(MonitorInfo Monitor, PixelBuffer Pixels);

/// <summary>Todos os monitores congelados no mesmo instante.</summary>
public sealed class FrozenScreen
{
    public FrozenScreen(IReadOnlyList<MonitorFrame> frames)
    {
        if (frames.Count == 0) throw new ArgumentException("Nenhum monitor capturado.", nameof(frames));
        foreach (var f in frames)
            if (f.Pixels.Width != f.Monitor.Bounds.Width || f.Pixels.Height != f.Monitor.Bounds.Height)
                throw new ArgumentException("A imagem não corresponde ao monitor.", nameof(frames));
        Frames = frames;
        Bounds = PixelRect.Union(frames.Select(f => f.Monitor.Bounds));
    }

    public IReadOnlyList<MonitorFrame> Frames { get; }
    public PixelRect Bounds { get; }

    /// <summary>Cor do pixel ou null se o ponto não pertence a nenhum monitor.</summary>
    public PixelColor? ColorAt(PixelPoint p)
    {
        foreach (var f in Frames)
            if (f.Monitor.Bounds.Contains(p))
                return f.Pixels[p.X - f.Monitor.Bounds.X, p.Y - f.Monitor.Bounds.Y];
        return null;
    }

    /// <summary>Recorta uma área, que pode atravessar monitores. Vãos entre monitores ficam pretos.</summary>
    public PixelBuffer Crop(PixelRect area)
    {
        area = area.Intersect(Bounds);
        if (area.IsEmpty) throw new ArgumentException("Área fora da tela.", nameof(area));

        var result = new PixelBuffer(area.Width, area.Height);
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(result.Data.AsSpan()).Fill(0xFF000000);
        foreach (var f in Frames)
        {
            var part = area.Intersect(f.Monitor.Bounds);
            if (part.IsEmpty) continue;
            for (int y = part.Y; y < part.Bottom; y++)
            {
                int src = (y - f.Monitor.Bounds.Y) * f.Pixels.Stride + (part.X - f.Monitor.Bounds.X) * 4;
                int dst = (y - area.Y) * result.Stride + (part.X - area.X) * 4;
                f.Pixels.Data.AsSpan(src, part.Width * 4).CopyTo(result.Data.AsSpan(dst));
            }
        }
        // A tela é sempre opaca; alguns drivers devolvem alfa zero.
        for (int i = 3; i < result.Data.Length; i += 4) result.Data[i] = 255;
        return result;
    }
}
