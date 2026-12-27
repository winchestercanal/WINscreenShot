using System.Diagnostics;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;
using WINscreenShot.Core.Translation;
using WINscreenShot.Imaging;
using WINscreenShot.Translation;

namespace WINscreenShot.App.Translation;

/// <summary>Conduz uma tradução: ler, pedir permissão, traduzir e desenhar sobre a imagem.</summary>
public sealed class TranslationFlow(SettingsStore settings, TranslatorFactory translators)
{
    private CancellationTokenSource? _running;
    private IReadOnlyList<TranslationAnnotation> _drawn = [];
    /// <summary>O que estava oculto quando a tradução foi feita.</summary>
    private IReadOnlyList<RectD> _covered = [];

    /// <summary>Correções do usuário nesta captura, pelo texto que o OCR leu.</summary>
    private readonly Dictionary<string, string> _corrections = [];
    /// <summary>O que já foi traduzido nesta captura: corrigir um parágrafo não gasta a cota com os outros.</summary>
    private readonly Dictionary<(string Translator, string Target, string Text), string> _known = [];
    private Reading? _last;

    private sealed record Reading(PixelRect Area, IReadOnlyList<RectD> Covered, bool Partial, IReadOnlyList<TextBlock> Blocks);

    public bool IsRunning => _running is not null;

    /// <param name="read">Lê o texto da área, sem o que estiver oculto.</param>
    /// <param name="hidden">A área com as ocultações aplicadas.</param>
    /// <param name="corrected">Só os textos mudaram: não lê a imagem de novo, a menos que a área ou as ocultações sejam outras.</param>
    /// <returns>true se a tradução terminou.</returns>
    public async Task<bool> RunAsync(OverlaySession session, Func<PixelRect, Task<OcrResult>> read, Func<PixelRect, Task<PixelBuffer>> hidden, bool corrected = false)
    {
        Cancel();
        if (session.Selection is not { } area) return false;
        var running = _running = new CancellationTokenSource();
        var cancel = running.Token;
        IReadOnlyList<TextBlock> blocks = [];
        try
        {
            if (translators.Create(settings.Current) is not { } translator) return Show(new(TranslationPhase.Setup, [], []));
            var covered = Covered(session);
            if (!corrected || _last is not { } last || last.Area != area || !last.Covered.SequenceEqual(covered))
            {
                bool selected = session.Text is { HasSelection: true };
                var text = selected ? session.Text!.SelectedResult : await read(area);
                covered = Covered(session);
                last = new(area, covered, selected, TextBlocks.Group(text, covered));
            }
            var image = await hidden(area);
            cancel.ThrowIfCancellationRequested();
            _last = last;
            bool partial = last.Partial;
            blocks = Corrected(last.Blocks);
            if (blocks.Count == 0) return Show(new(TranslationPhase.Empty, [], []));

            if (await translator.GetOnlineDestinationAsync(cancel) is { } destination && !settings.Current.OnlineConsent.Contains(destination))
                return Show(new(TranslationPhase.Consent, blocks, [], translator.Name, destination));

            Show(new(TranslationPhase.Translating, blocks, [], translator.Name));
            long start = Stopwatch.GetTimestamp();
            var target = Language.Find(settings.Current.TranslationTarget);
            string[] missing = [.. blocks.Select(b => b.Text).Where(t => t.Length > 0 && !_known.ContainsKey(Key(t))).Distinct()];
            if (missing.Length > 0)
            {
                var result = await translator.TranslateAsync(missing, target, cancel);
                foreach (var (text, translation) in missing.Zip(result.Texts)) _known[Key(text)] = translation;
            }
            cancel.ThrowIfCancellationRequested();
            string[] texts = [.. blocks.Select(b => b.Text.Length == 0 ? "" : _known[Key(b.Text)])];
            double translated = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var drawn = TranslationLayout.Build(image, area, blocks, texts, p => MonitorLayout.At(session.Monitors, new((int)p.X, (int)p.Y)).Scale);
            session.PutTranslations(drawn, !partial);
            (_drawn, _covered) = ([.. session.Annotations.Visible.OfType<TranslationAnnotation>()], covered);
            Log.Info($"Tradução de {missing.Length} blocos em {translated:0} ms, desenho preparado em {Stopwatch.GetElapsedTime(start).TotalMilliseconds - translated:0} ms");
            Show(new(TranslationPhase.Done, blocks, texts, translator.Name));
            return true;

            (string, string, string) Key(string text) => (translator.Name, target.Code, text);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return false; }
        catch (TranslationException e)
        {
            Log.Info($"Tradução não concluída: {e.Message}");
            return Show(new(TranslationPhase.Failed, blocks, [], null, Describe(e.Error)));
        }
        catch (Exception e)
        {
            Log.Error("Tradução", e);
            return Show(new(TranslationPhase.Failed, blocks, [], null, e is OcrUnavailableException ? Texts.OcrMissing : Texts.TranslationFailed));
        }
        finally
        {
            if (_running == running) _running = null;
            running.Dispose();
        }

        bool Show(TranslationState state)
        {
            if (!cancel.IsCancellationRequested) session.SetTranslation(state);
            return false;
        }
    }

    public void Cancel()
    {
        _running?.Cancel();
        _running = null;
    }

    /// <param name="read">O texto como o OCR leu.</param>
    public void Correct(string read, string text) => _corrections[read] = text.Trim();

    public IReadOnlyList<TextBlock> Corrected(IReadOnlyList<TextBlock> blocks) =>
        [.. blocks.Select(b => _corrections.TryGetValue(b.Read, out var text) ? b with { Text = text } : b)];

    /// <summary>O próximo pedido traduz tudo de novo.</summary>
    public void Refresh() => _known.Clear();

    public void Forget()
    {
        Cancel();
        _corrections.Clear();
        _known.Clear();
        _last = null;
        (_drawn, _covered) = ([], []);
    }

    public static bool IsOnImage(OverlaySession session) => session.Annotations.Visible.Any(a => a is TranslationAnnotation);

    /// <summary>Alterna entre a imagem original e a traduzida.</summary>
    public void ToggleOnImage(OverlaySession session)
    {
        if (IsOnImage(session)) session.PutTranslations([], true);
        // Um dado ocultado depois da tradução ainda estaria escrito nela.
        else if (!_covered.SequenceEqual(Covered(session))) session.RequestTranslation();
        else session.PutTranslations(_drawn, true);
    }

    private static List<RectD> Covered(OverlaySession session) =>
        [.. session.Annotations.Visible.Where(a => a.Kind.IsRedaction()).Select(a => a is StrokeAnnotation s ? s.Bounds.Inflate(s.Thickness / 2) : a.Bounds)];

    /// <summary>Guarda a permissão para este destino.</summary>
    public void Allow(string destination) => settings.Save(settings.Current with { OnlineConsent = [.. settings.Current.OnlineConsent.Append(destination).Distinct()] });

    public static string Describe(TranslationError error) => error switch
    {
        TranslationError.Unreachable => Texts.TranslationUnreachable,
        TranslationError.Timeout => Texts.TranslationTimeout,
        TranslationError.InvalidKey => Texts.TranslationInvalidKey,
        TranslationError.QuotaExceeded => Texts.TranslationQuota,
        TranslationError.TooManyRequests => Texts.TranslationBusy,
        TranslationError.TooLong => Texts.TranslationTooLong,
        TranslationError.ModelMissing => Texts.TranslationModelMissing,
        _ => Texts.TranslationFailed,
    };
}
