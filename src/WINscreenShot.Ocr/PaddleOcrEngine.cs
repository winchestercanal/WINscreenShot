using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using RapidOcrNet;
using SkiaSharp;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Imaging;
using OcrResult = WINscreenShot.Core.Ocr.OcrResult;

namespace WINscreenShot.Ocr;

/// <summary>
/// PP-OCRv5 (PaddleOCR) local. Mais lento que o motor do Windows, mas lê o que ele ignora: MAC, IPv6, números repetidos
/// e fontes de código. Os modelos são carregados a cada leitura e liberados em seguida, porque ocupam centenas de MB.
/// </summary>
public sealed class PaddleOcrEngine : IOcrEngine
{
    private const long SmallArea = 1_000_000;
    private const int MaxSide = 4000;
    private const double CoarseSide = 700, SureScore = 0.7;
    /// <summary>Quanto a caixa do modelo é mais alta que as letras.</summary>
    private const double BoxSlack = 1.45;
    private static readonly string Models = Path.Combine(AppContext.BaseDirectory, "models", "v5");
    private readonly SemaphoreSlim _gate = new(1);

    public IReadOnlyList<string> InstalledLanguages => ["pt", "en"];

    public async Task<OcrResult> RecognizeAsync(PixelBuffer image) => (await RunAsync(image, false))[0];

    /// <summary>
    /// Para títulos e texto sobre fotos: uma leitura reduzida, porque o modelo não enxerga letras muito grandes, e a normal.
    /// Sobre textura as caixas são ajustadas às letras, e o que foi lido com pouca certeza fica de fora.
    /// </summary>
    public async Task<(OcrResult Coarse, OcrResult Fine)> RecognizeStyledAsync(PixelBuffer image)
    {
        var both = await RunAsync(image, true);
        return (both[0], both[1]);
    }

    private async Task<OcrResult[]> RunAsync(PixelBuffer image, bool styled)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(() => Recognize(image, styled)); }
        finally { _gate.Release(); }
    }

    /// <summary>A versão oficial do ONNX Runtime para Windows emite eventos de uso por padrão.</summary>
    static PaddleOcrEngine() => OrtEnv.Instance().DisableTelemetryEvents();

    private static OcrResult[] Recognize(PixelBuffer image, bool styled)
    {
        int cores = Environment.ProcessorCount;
        using var session = RapidOcr.GetDefaultSessionOptions();
        session.IntraOpNumThreads = Math.Clamp(cores / 2, 1, 8);
        using var engine = new RapidOcr();
        engine.InitModels(Path.Combine(Models, "ch_PP-OCRv5_mobile_det.onnx"), Path.Combine(Models, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),
            Path.Combine(Models, "latin_PP-OCRv5_rec_mobile_infer.onnx"), Path.Combine(Models, "ppocrv5_latin_dict.txt"), session);
        double normal = (long)image.Width * image.Height <= SmallArea ? 2 : 1;
        if (!styled) return [Read(engine, image, normal, false)];
        double coarse = Math.Min(0.5, CoarseSide / Math.Max(image.Width, image.Height));
        return [Read(engine, image, coarse, true), Read(engine, image, normal, true)];
    }

    private static OcrResult Read(RapidOcr engine, PixelBuffer image, double scale, bool styled)
    {
        var input = scale == 1 ? image : ImageScaler.Enlarge(image, scale, 0);
        using var bitmap = new SKBitmap(new SKImageInfo(input.Width, input.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(input.Data, 0, bitmap.GetPixels(), input.Data.Length);
        int cores = Environment.ProcessorCount;
        var raw = engine.Detect(bitmap, RapidOcrOptions.Default with
        {
            DoAngle = false,
            ReturnWordBox = true,
            ImgResize = 0, // reduzir a imagem apagaria textos pequenos
            MaxSideLen = MaxSide,
            RecMaxDegreeOfParallelism = Math.Clamp(cores / 3, 1, 6),
        });
        return new OcrResult([.. raw.TextBlocks.Where(b => !styled || IsSure(b)).Select(b => Tighten(ToLine(b), input, styled)).Where(l => l.Words.Count > 0)]).Transform(1 / scale, 0, 0);
    }

    private static bool IsSure(TextBlock block) => block.CharScores is not { Length: > 0 } scores || scores.Average() >= SureScore;

    /// <summary>
    /// O modelo devolve caixas com folga vertical, que cobririam a linha vizinha. Corta nas faixas lisas acima e abaixo
    /// do texto; sobre fundo com textura não há faixa lisa e a caixa fica como veio, que é o seguro para ocultar.
    /// </summary>
    private static OcrLine Tighten(OcrLine line, PixelBuffer image, bool styled)
    {
        if (line.Words.Count == 0) return line;
        var b = line.Bounds;
        int left = Math.Clamp((int)b.Left, 0, image.Width - 1), right = Math.Clamp((int)b.Right, left + 1, image.Width);
        int top = Math.Clamp((int)b.Top, 0, image.Height - 1), bottom = Math.Clamp((int)b.Bottom, top + 1, image.Height), middle = (top + bottom) / 2;
        int gap = Math.Max(2, (int)(b.Height * 0.12)); // acentos e pingos ficam separados da letra
        if (IsFlat(middle)) return line;
        int first = Edge(-1, top - 1), last = Edge(1, bottom);
        if (styled && (first <= top || last >= bottom - 1))
        {
            double extra = b.Height * (1 - 1 / BoxSlack) / 2;
            return new([.. line.Words.Select(w => w with { Bounds = new(w.Bounds.Left, b.Top + extra, w.Bounds.Right, b.Bottom - extra) })]);
        }
        return new([.. line.Words.Select(w => w with { Bounds = new(w.Bounds.Left, Math.Max(w.Bounds.Top, first), w.Bounds.Right, Math.Min(w.Bounds.Bottom, last + 1)) })]);

        int Edge(int step, int limit)
        {
            int ink = middle;
            for (int y = middle; y != limit && Math.Abs(y - ink) <= gap; y += step)
                if (!IsFlat(y)) ink = y;
            return ink;
        }

        bool IsFlat(int y)
        {
            int min = 255, max = 0;
            for (int x = left; x < right; x++)
            {
                int i = (y * image.Width + x) * 4, v = (image.Data[i] + 2 * image.Data[i + 1] + image.Data[i + 2]) / 4;
                (min, max) = (Math.Min(min, v), Math.Max(max, v));
            }
            return max - min < 24;
        }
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
