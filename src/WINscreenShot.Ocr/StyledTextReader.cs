using System.Runtime.InteropServices;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;

namespace WINscreenShot.Ocr;

/// <summary>
/// Leitura para a tradução. O motor do Windows lê bem a interface; títulos grandes, letras com brilho e texto sobre fotos
/// ele costuma perder, então, quando há fotos na área, o PP-OCRv5 completa o que faltou.
/// </summary>
public sealed class StyledTextReader(IOcrEngine windows, PaddleOcrEngine paddle) : IOcrEngine
{
    private const int Tile = 24;
    private const double RepeatedPixels = 0.5, PictureShare = 0.03;

    public IReadOnlyList<string> InstalledLanguages => windows.InstalledLanguages;

    public async Task<OcrResult> RecognizeAsync(PixelBuffer image)
    {
        var plain = windows.RecognizeAsync(image);
        if (!await Task.Run(() => HasPicture(image))) return await plain;
        var styled = paddle.RecognizeStyledAsync(image);
        OcrResult result;
        bool missing = false;
        try { result = await plain; }
        catch (OcrUnavailableException) { (result, missing) = (OcrResult.Empty, true); }
        try
        {
            // A leitura reduzida é a melhor para letras grandes; a normal só preenche o que ainda falta.
            var (coarse, fine) = await styled;
            result = OcrMerge.Complete(OcrMerge.Complete(result, coarse, replace: true), fine);
        }
        catch (Exception e) when (!missing) { Log.Error("Leitura de texto estilizado", e); }
        return result;
    }

    /// <summary>Interface tem cores que se repetem de um pixel para o outro; foto e ilustração quase não têm.</summary>
    public static bool HasPicture(PixelBuffer image)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(image.Data.AsSpan());
        int tiles = 0, pictures = 0;
        for (int top = 0; top + Tile <= image.Height; top += Tile)
            for (int left = 0; left + Tile <= image.Width; left += Tile, tiles++)
            {
                int same = 0;
                for (int y = top; y < top + Tile; y++)
                {
                    var row = pixels.Slice(y * image.Width + left, Tile);
                    for (int x = 1; x < Tile; x++)
                        if (row[x] == row[x - 1]) same++;
                }
                if (same < Tile * (Tile - 1) * RepeatedPixels) pictures++;
            }
        return pictures > tiles * PictureShare;
    }
}
