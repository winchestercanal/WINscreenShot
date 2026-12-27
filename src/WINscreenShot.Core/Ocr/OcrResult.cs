using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Core.Ocr;

/// <param name="Bounds">Em pixels da imagem reconhecida ou, depois de Offset, da tela.</param>
public sealed record OcrWord(string Text, RectD Bounds);

public sealed record OcrLine(IReadOnlyList<OcrWord> Words)
{
    public string Text => string.Join(' ', Words.Select(w => w.Text));

    public RectD Bounds => new(Words.Min(w => w.Bounds.Left), Words.Min(w => w.Bounds.Top), Words.Max(w => w.Bounds.Right), Words.Max(w => w.Bounds.Bottom));
}

public sealed record OcrResult(IReadOnlyList<OcrLine> Lines)
{
    public static readonly OcrResult Empty = new([]);

    public string Text => string.Join(Environment.NewLine, Lines.Select(l => l.Text));

    public OcrResult Transform(double scale, double dx, double dy) => new([.. Lines.Select(l => new OcrLine([.. l.Words.Select(w => w with
    {
        Bounds = Transform(w.Bounds, scale, dx, dy),
    })]))]);

    public static RectD Transform(RectD r, double scale, double dx, double dy) =>
        new(r.Left * scale + dx, r.Top * scale + dy, r.Right * scale + dx, r.Bottom * scale + dy);
}

/// <summary>Reconhecimento de texto local. Permite trocar o motor sem mexer no resto do app.</summary>
public interface IOcrEngine
{
    /// <summary>Idiomas instalados, em formato BCP-47.</summary>
    IReadOnlyList<string> InstalledLanguages { get; }

    /// <exception cref="OcrUnavailableException">Nenhum idioma de OCR instalado.</exception>
    Task<OcrResult> RecognizeAsync(PixelBuffer image);
}

public sealed class OcrUnavailableException() : Exception("Nenhum idioma de OCR instalado.");
