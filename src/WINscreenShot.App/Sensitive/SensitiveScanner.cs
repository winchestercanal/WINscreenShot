using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Sensitive;

public sealed record ScanResult(OcrResult Text, IReadOnlyList<Detection> Detections);

/// <summary>Lê a imagem com dois motores: o rápido oculta quase tudo na hora e o preciso completa em seguida.</summary>
public sealed class SensitiveScanner(IOcrEngine fast, IOcrEngine precise, Func<AppSettings> settings)
{
    /// <param name="found">Chamado na thread de quem chamou, uma vez por motor.</param>
    /// <returns>false se algum motor falhou e a busca pode estar incompleta.</returns>
    public async Task<bool> ScanAsync(PixelBuffer image, Action<ScanResult> found)
    {
        var s = settings();
        var detector = new SensitiveDetector(s.SensitiveTerms, s.SensitivePatterns);
        List<Task<ScanResult>> pending = [ReadAsync(fast), ReadAsync(precise)];
        bool complete = true;
        while (pending.Count > 0)
        {
            var done = await Task.WhenAny(pending);
            pending.Remove(done);
            try { found(await done); }
            catch (OcrUnavailableException) when (pending.Count > 0) { } // sem idioma no Windows, o outro motor dá conta
            catch (Exception e)
            {
                Log.Error("Busca de dados sensíveis", e);
                complete = false;
            }
        }
        return complete;

        async Task<ScanResult> ReadAsync(IOcrEngine engine)
        {
            var text = await engine.RecognizeAsync(image);
            return new(text, await Task.Run(() => detector.Detect(text)));
        }
    }
}
