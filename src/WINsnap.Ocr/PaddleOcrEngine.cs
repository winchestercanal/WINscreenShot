using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using RapidOcrNet;
using SkiaSharp;
using WINsnap.Core.Annotations;
using WINsnap.Core.Imaging;
using WINsnap.Core.Ocr;
using WINsnap.Imaging;
using OcrResult = WINsnap.Core.Ocr.OcrResult;

namespace WINsnap.Ocr;

/// <summary>
/// PP-OCRv5 (PaddleOCR) local. Mais lento que o motor do Windows, mas lê o que ele ignora: MAC, IPv6, números repetidos
/// e fontes de código. Os modelos são carregados a cada leitura e liberados em seguida, porque ocupam centenas de MB.
/// </summary>
public sealed class PaddleOcrEngine : IOcrEngine
{
    private const long SmallArea = 1_000_000;
    private const int MaxSide = 4000;
    private static readonly string Models = Path.Combine(AppContext.BaseDirectory, "models", "v5");
    private readonly SemaphoreSlim _gate = new(1);

    public IReadOnlyList<string> InstalledLanguages => ["pt", "en"];

    public async Task<OcrResult> RecognizeAsync(PixelBuffer image)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(() => Recognize(image)); }
        finally { _gate.Release(); }
    }

    /// <summary>A versão oficial do ONNX Runtime para Windows emite eventos de uso por padrão.</summary>
    static PaddleOcrEngine() => OrtEnv.Instance().DisableTelemetryEvents();

    private static OcrResult Recognize(PixelBuffer image)
    {
        double scale = (long)image.Width * image.Height <= SmallArea ? 2 : 1;
        var input = scale == 1 ? image : ImageScaler.Enlarge(image, scale, 0);
        using var bitmap = new SKBitmap(new SKImageInfo(input.Width, input.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(input.Data, 0, bitmap.GetPixels(), input.Data.Length);

        int cores = Environment.ProcessorCount;
        using var session = RapidOcr.GetDefaultSessionOptions();
        session.IntraOpNumThreads = Math.Clamp(cores / 2, 1, 8);
        using var engine = new RapidOcr();
        engine.InitModels(Path.Combine(Models, "ch_PP-OCRv5_mobile_det.onnx"), Path.Combine(Models, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),
            Path.Combine(Models, "latin_PP-OCRv5_rec_mobile_infer.onnx"), Path.Combine(Models, "ppocrv5_latin_dict.txt"), session);
        var raw = engine.Detect(bitmap, RapidOcrOptions.Default with
        {
            DoAngle = false,
            ReturnWordBox = true,
            ImgResize = 0, // reduzir a imagem apagaria textos pequenos
            MaxSideLen = MaxSide,
            RecMaxDegreeOfParallelism = Math.Clamp(cores / 3, 1, 6),
        });
        return new OcrResult([.. raw.TextBlocks.Select(ToLine).Where(l => l.Words.Count > 0)]).Transform(1 / scale, 0, 0);
    }

    private static OcrLine ToLine(TextBlock block)
    {
        var words = (block.WordResults ?? []).Where(w => !string.IsNullOrWhiteSpace(w.Text)).ToList();
        if (words.Count > 0 && string.Concat(words.Select(w => w.Text)).Replace(" ", "") == block.Text.Replace(" ", ""))
            return new([.. words.Select(w => new OcrWord(w.Text.Trim(), BoundsOf(w.BoxPoints)))]);

        // Sem as caixas por palavra, divide a linha pela quantidade de caracteres.
        var line = BoundsOf(block.BoxPoints);
        double unit = line.Width / Math.Max(1, block.Text.Length);
        var split = new List<OcrWord>();
        int at = 0;
        foreach (var word in block.Text.Split(' '))
        {
            if (word.Length > 0) split.Add(new(word, new(line.Left + at * unit, line.Top, line.Left + (at + word.Length) * unit, line.Bottom)));
            at += word.Length + 1;
        }
        return new(split);
    }

    private static RectD BoundsOf(SKPointI[] points) =>
        new(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
}
