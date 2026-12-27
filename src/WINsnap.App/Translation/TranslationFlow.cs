using System.Diagnostics;
using WINsnap.App.Resources;
using WINsnap.Core.Annotations;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Ocr;
using WINsnap.Core.Overlay;
using WINsnap.Core.Settings;
using WINsnap.Core.Translation;
using WINsnap.Imaging;
using WINsnap.Translation;

namespace WINsnap.App.Translation;

/// <summary>Conduz uma tradução: ler, pedir permissão, traduzir e desenhar sobre a imagem.</summary>
public sealed class TranslationFlow(SettingsStore settings, TranslatorFactory translators)
{
    private CancellationTokenSource? _running;
    private IReadOnlyList<TranslationAnnotation> _drawn = [];
    /// <summary>O que estava oculto quando a tradução foi feita.</summary>
    private IReadOnlyList<RectD> _covered = [];

    public bool IsRunning => _running is not null;

    /// <param name="read">Lê o texto da área, sem o que estiver oculto.</param>
    /// <param name="hidden">A área com as ocultações aplicadas.</param>
    /// <returns>true se a tradução terminou.</returns>
    public async Task<bool> RunAsync(OverlaySession session, Func<PixelRect, Task<OcrResult>> read, Func<PixelRect, Task<PixelBuffer>> hidden)
    {
        Cancel();
        if (session.Selection is not { } area) return false;
        var running = _running = new CancellationTokenSource();
        var cancel = running.Token;
        IReadOnlyList<TextBlock> blocks = [];
        try
        {
            if (translators.Create(settings.Current) is not { } translator) return Show(new(TranslationPhase.Setup, [], []));
            bool partial = session.Text is { HasSelection: true };
            var text = partial ? session.Text!.SelectedResult : await read(area);
            var image = await hidden(area);
            cancel.ThrowIfCancellationRequested();
            var covered = Covered(session);
            blocks = TextBlocks.Group(text, covered);
            if (blocks.Count == 0) return Show(new(TranslationPhase.Empty, [], []));

            if (await translator.GetOnlineDestinationAsync(cancel) is { } destination && !settings.Current.OnlineConsent.Contains(destination))
                return Show(new(TranslationPhase.Consent, blocks, [], translator.Name, destination));

            Show(new(TranslationPhase.Translating, blocks, [], translator.Name));
            long start = Stopwatch.GetTimestamp();
            var result = await translator.TranslateAsync([.. blocks.Select(b => b.Text)], Language.Find(settings.Current.TranslationTarget), cancel);
            cancel.ThrowIfCancellationRequested();
            double translated = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var drawn = TranslationLayout.Build(image, area, blocks, result.Texts, p => MonitorLayout.At(session.Monitors, new((int)p.X, (int)p.Y)).Scale);
            session.PutTranslations(drawn, !partial);
            (_drawn, _covered) = ([.. session.Annotations.Visible.OfType<TranslationAnnotation>()], covered);
            Log.Info($"Tradução de {blocks.Count} blocos em {translated:0} ms, desenho preparado em {Stopwatch.GetElapsedTime(start).TotalMilliseconds - translated:0} ms");
            Show(new(TranslationPhase.Done, blocks, result.Texts, translator.Name));
            return true;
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

    public void Forget()
    {
        Cancel();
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
