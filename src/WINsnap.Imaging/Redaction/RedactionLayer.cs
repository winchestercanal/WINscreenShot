using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using WINsnap.Core.Annotations;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;

namespace WINsnap.Imaging.Redaction;

/// <summary>Pixels que substituem uma área da captura. Fora da máscara, o alfa é zero.</summary>
public sealed class RedactionPatch(PixelRect area, PixelBuffer pixels)
{
    private BitmapSource? _image;

    public PixelRect Area => area;
    public PixelBuffer Pixels => pixels;

    public BitmapSource Image
    {
        get
        {
            if (_image is not null) return _image;
            _image = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null, pixels.Data, pixels.Stride);
            _image.Freeze();
            return _image;
        }
    }
}

/// <summary>
/// Calcula as áreas ocultadas a partir da tela congelada. A tela e a exportação usam os mesmos pixels,
/// e só é refeito o que mudou.
/// </summary>
/// <param name="failed">Avisado quando um efeito falha; a área vira tarja preta, nunca fica exposta.</param>
public sealed class RedactionLayer(FrozenScreen screen, Action<Exception>? failed = null)
{
    private sealed record Entry(Annotation Source, bool Preview, IReadOnlyList<RedactionPatch> Under, RedactionPatch Patch);

    private Dictionary<Guid, Entry> _entries = [];

    /// <summary>Carrega o OpenCV antes do primeiro uso.</summary>
    public static void WarmUp()
    {
        var pixels = PixelEffects.Solid(40, 40, 0x808080);
        PixelEffects.Blur(pixels, new(10, 10, 20, 20), 6);
        MagicEraser.Erase(pixels, new(10, 10, 20, 20), null);
    }

    /// <param name="preview">Verdadeiro durante um arrasto: prefere velocidade.</param>
    public IReadOnlyDictionary<Guid, RedactionPatch> Update(IEnumerable<Annotation> annotations, bool preview = false)
    {
        var next = new Dictionary<Guid, Entry>();
        var below = new List<RedactionPatch>();
        foreach (var a in annotations)
        {
            if (!a.Kind.IsRedaction()) continue;
            var area = AreaOf(a).Intersect(screen.Bounds);
            if (area.IsEmpty) continue;
            var context = ContextOf(a, area);
            RedactionPatch[] under = [.. below.Where(p => !p.Area.Intersect(context).IsEmpty)];
            if (!_entries.TryGetValue(a.Id, out var entry) || entry.Preview && !preview || !entry.Source.Equals(a) || !entry.Under.SequenceEqual(under))
                entry = new(a, preview && a.Kind == ToolKind.Eraser, under, Build(a, area, context, under, preview));
            next[a.Id] = entry;
            below.Add(entry.Patch);
        }
        _entries = next;
        return next.ToDictionary(e => e.Key, e => e.Value.Patch);
    }

    private static PixelRect AreaOf(Annotation a)
    {
        double grow = a is StrokeAnnotation s ? s.Thickness / 2 : 0;
        var b = a.Bounds.Inflate(grow);
        int left = (int)Math.Floor(b.Left), top = (int)Math.Floor(b.Top);
        return PixelRect.FromEdges(left, top, Math.Max(left + 1, (int)Math.Ceiling(b.Right)), Math.Max(top + 1, (int)Math.Ceiling(b.Bottom)));
    }

    /// <summary>Área lida pelo efeito. Não passa para o monitor vizinho, que mostra outra coisa.</summary>
    private PixelRect ContextOf(Annotation a, PixelRect area)
    {
        int margin = a.Kind switch
        {
            ToolKind.Blur => (int)Math.Ceiling(a.PixelSize * 3),
            ToolKind.Eraser => MagicEraser.MarginFor(area),
            _ => 0,
        };
        var wide = PixelRect.FromEdges(area.X - margin, area.Y - margin, area.Right + margin, area.Bottom + margin).Intersect(screen.Bounds);
        foreach (var f in screen.Frames)
            if (f.Monitor.Bounds.Intersect(area) == area) return wide.Intersect(f.Monitor.Bounds);
        return wide;
    }

    private RedactionPatch Build(Annotation a, PixelRect area, PixelRect context, RedactionPatch[] under, bool preview)
    {
        try
        {
            var mask = a is StrokeAnnotation stroke ? MaskOf(stroke, area) : null;
            PixelBuffer pixels;
            if (a.Kind == ToolKind.Bar) pixels = PixelEffects.Solid(area.Width, area.Height, a.Style.Color);
            else
            {
                var input = screen.Crop(context);
                foreach (var p in under) Overlay(p, input, context);
                var region = new PixelRect(area.X - context.X, area.Y - context.Y, area.Width, area.Height);
                pixels = a.Kind switch
                {
                    ToolKind.Blur => PixelEffects.Blur(input, region, a.PixelSize),
                    ToolKind.Mosaic => PixelEffects.Mosaic(input, region, Math.Max(2, (int)Math.Round(a.PixelSize))),
                    _ => MagicEraser.Erase(input, region, mask, preview).Pixels,
                };
            }
            if (mask is not null) CutOut(pixels, mask);
            return new(area, pixels);
        }
        catch (Exception e)
        {
            failed?.Invoke(e);
            return new(area, PixelEffects.Solid(area.Width, area.Height, 0));
        }
    }

    /// <summary>Sem suavização: meio pixel transparente deixaria parte do original aparecer.</summary>
    private static byte[] MaskOf(StrokeAnnotation stroke, PixelRect area)
    {
        using var mask = new Mat(area.Height, area.Width, MatType.CV_8UC1, Scalar.All(0));
        var points = stroke.Points.Select(p => new Point((int)Math.Floor(p.X) - area.X, (int)Math.Floor(p.Y) - area.Y)).ToArray();
        if (points.Length == 1) points = [points[0], points[0]];
        Cv2.Polylines(mask, [points], false, Scalar.All(255), Math.Max(1, (int)Math.Round(stroke.Thickness)), LineTypes.Link8);
        mask.GetArray(out byte[] bytes);
        return bytes;
    }

    private static void CutOut(PixelBuffer pixels, byte[] mask)
    {
        var target = MemoryMarshal.Cast<byte, uint>(pixels.Data.AsSpan());
        for (int i = 0; i < mask.Length; i++)
            if (mask[i] == 0) target[i] = 0;
    }

    /// <summary>Um efeito enxerga o resultado dos anteriores, nunca o que eles esconderam.</summary>
    private static void Overlay(RedactionPatch patch, PixelBuffer target, PixelRect context)
    {
        var part = patch.Area.Intersect(context);
        var source = MemoryMarshal.Cast<byte, uint>(patch.Pixels.Data.AsSpan());
        var pixels = MemoryMarshal.Cast<byte, uint>(target.Data.AsSpan());
        for (int y = part.Y; y < part.Bottom; y++)
            for (int x = part.X; x < part.Right; x++)
            {
                uint p = source[(y - patch.Area.Y) * patch.Area.Width + x - patch.Area.X];
                if (p != 0) pixels[(y - context.Y) * context.Width + x - context.X] = p;
            }
    }
}
