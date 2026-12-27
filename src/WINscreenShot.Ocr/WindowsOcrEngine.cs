using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Imaging;
using OcrLine = WINscreenShot.Core.Ocr.OcrLine;
using OcrResult = WINscreenShot.Core.Ocr.OcrResult;
using OcrWord = WINscreenShot.Core.Ocr.OcrWord;

namespace WINscreenShot.Ocr;

/// <summary>Motor de OCR que vem com o Windows. Roda no próprio PC.</summary>
public sealed class WindowsOcrEngine : IOcrEngine
{
    private const double MaxScale = 2.5, MaxPixels = 16_000_000;
    private const int Margin = 24;

    public IReadOnlyList<string> InstalledLanguages => [.. OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag)];

    public async Task<OcrResult> RecognizeAsync(PixelBuffer image)
    {
        var engine = CreateEngine() ?? throw new OcrUnavailableException();
        double scale = ScaleFor(image.Width, image.Height), margin = Margin;
        return await Task.Run(async () =>
        {
            using var bitmap = ToBitmap(ImageScaler.Enlarge(image, scale, Margin));
            var raw = await engine.RecognizeAsync(bitmap);
            var lines = raw.Lines.Select(l => new OcrLine([.. l.Words.Select(w => new OcrWord(w.Text, new(w.BoundingRect.Left, w.BoundingRect.Top, w.BoundingRect.Right, w.BoundingRect.Bottom)))]));
            return new OcrResult([.. lines.Where(l => l.Words.Count > 0)]).Transform(1 / scale, -margin / scale, -margin / scale);
        });
    }

    /// <summary>
    /// Textos de tela são pequenos para o motor: ampliar 2,5 vezes baixou o erro de 18% para 5% em letras de 12 px.
    /// Áreas grandes ampliam menos, para caber no limite do motor e no tempo.
    /// </summary>
    public static double ScaleFor(int width, int height) => Math.Min(MaxScale, Math.Min(
        ((double)OcrEngine.MaxImageDimension - 2 * Margin) / Math.Max(width, height),
        Math.Max(1, Math.Sqrt(MaxPixels / ((double)width * height)))));

    private static OcrEngine? CreateEngine() => OcrEngine.TryCreateFromUserProfileLanguages()
        ?? OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(e => e is not null);

    private static SoftwareBitmap ToBitmap(PixelBuffer image) =>
        SoftwareBitmap.CreateCopyFromBuffer(image.Data.AsBuffer(), BitmapPixelFormat.Bgra8, image.Width, image.Height, BitmapAlphaMode.Ignore);
}
