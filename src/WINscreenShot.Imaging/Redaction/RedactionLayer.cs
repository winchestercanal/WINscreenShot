using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OpenCvSharp;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Imaging.Redaction;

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
            if (!a.Kind.IsRedaction() && a is not TranslationAnnotation) continue;
            var area = AreaOf(a).Intersect(screen.Bounds);
            if (area.IsEmpty) continue;
            var context = ContextOf(a, area);
            RedactionPatch[] under = [.. below.Where(p => !p.Area.Intersect(context).IsEmpty)];
            if (!_entries.TryGetValue(a.Id, out var entry) || entry.Preview && !preview || !SamePixels(entry.Source, a) || !entry.Under.SequenceEqual(under))
                entry = new(a, preview && a.Kind == ToolKind.Eraser, under, Build(a, area, context, under, preview));
            next[a.Id] = entry;
            below.Add(entry.Patch);
        }
        _entries = next;
        return next.ToDictionary(e => e.Key, e => e.Value.Patch);
    }

    /// <summary>Mover ou redimensionar uma tradução não muda o que ela apaga.</summary>
    private static bool SamePixels(Annotation a, Annotation b) => a is TranslationAnnotation x && b is TranslationAnnotation y ? x.Cover == y.Cover && x.Letters == y.Letters : a.Equals(b);

    private static PixelRect AreaOf(Annotation a)
    {
        double grow = a is StrokeAnnotation s ? s.Thickness / 2 : 0;
        var b = a is TranslationAnnotation t ? t.CoverBounds : a.Bounds.Inflate(grow);
        int left = (int)Math.Floor(b.Left), top = (int)Math.Floor(b.Top);
        return PixelRect.FromEdges(left, top, Math.Max(left + 1, (int)Math.Ceiling(b.Right)), Math.Max(top + 1, (int)Math.Ceiling(b.Bottom)));
    }

    /// <summary>Área lida pelo efeito. Não passa para o monitor vizinho, que mostra outra coisa.</summary>
    private PixelRect ContextOf(Annotation a, PixelRect area)
    {
        int margin = a.Kind switch
        {
            ToolKind.Blur => (int)Math.Ceiling(a.PixelSize * 3),
            ToolKind.Eraser or ToolKind.Translation => MagicEraser.MarginFor(area),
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
            var mask = a switch { StrokeAnnotation stroke => MaskOf(stroke, area), TranslationAnnotation t => MaskOf(t, area), _ => null };
            PixelBuffer pixels;
            if (a.Kind == ToolKind.Bar) pixels = PixelEffects.Solid(area.Width, area.Height, a.Style.Color);
            else
            {
                var input = screen.Crop(context);
                foreach (var p in under) Overlay(p, input, context);
                var region = new PixelRect(area.X - context.X, area.Y - context.Y, area.Width, area.Height);
                if (a is TranslationAnnotation { Letters: { } letters }) KeepLetters(mask!, input, region, letters);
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

    private static byte[] MaskOf(TranslationAnnotation translation, PixelRect area)
    {
        var mask = new byte[area.Width * area.Height];
        foreach (var r in translation.Cover)
        {
            int left = Math.Max(0, (int)Math.Floor(r.Left) - area.X), right = Math.Min(area.Width, (int)Math.Ceiling(r.Right) - area.X);
            for (int y = Math.Max(0, (int)Math.Floor(r.Top) - area.Y); y < Math.Min(area.Height, (int)Math.Ceiling(r.Bottom) - area.Y); y++)
                if (right > left) mask.AsSpan(y * area.Width + left, right - left).Fill(255);
        }
        return mask;
    }

    /// <summary>Tira da máscara o que não tem a cor das letras.</summary>
    private static void KeepLetters(byte[] mask, PixelBuffer input, PixelRect region, LetterInk letters)
    {
        using var found = new Mat(region.Height, region.Width, MatType.CV_8UC1, Scalar.All(0));
        for (int y = 0, i = 0; y < region.Height; y++)
            for (int x = 0; x < region.Width; x++, i++)
                if (mask[i] != 0 && TextInk.Distance(TextInk.Pixel(input, region.X + x, region.Y + y), letters.Color) <= letters.Tolerance) found.Set<byte>(y, x, 255);
        using var kernel = Cv2.GetStructuringElement(MorphShapes.Ellipse, new Size(letters.Grow * 2 + 1, letters.Grow * 2 + 1));
        Cv2.Dilate(found, found, kernel);
        found.GetArray(out byte[] grown);
        for (int i = 0; i < mask.Length; i++) mask[i] = Math.Min(mask[i], grown[i]);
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
