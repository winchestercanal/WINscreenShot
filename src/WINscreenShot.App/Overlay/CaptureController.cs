using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WINscreenShot.App.Resources;
using WINscreenShot.App.Sensitive;
using WINscreenShot.App.Services;
using WINscreenShot.App.Shell;
using WINscreenShot.App.Translation;
using WINscreenShot.Capture;
using WINscreenShot.Core.Annotations;
using WINscreenShot.Core.Detection;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WINscreenShot.Core.Ocr;
using WINscreenShot.Core.Overlay;
using WINscreenShot.Core.Settings;
using WINscreenShot.Imaging;
using WINscreenShot.Imaging.Redaction;
using WINscreenShot.Translation;

namespace WINscreenShot.App.Overlay;

public enum CaptureKind { Image, Text, Translation }

/// <summary>Conduz uma captura: congelar, mostrar o overlay, executar a ação e liberar a memória.</summary>
public sealed class CaptureController
{
    private readonly IScreenCapturer _capturer;
    private readonly OverlayPresenter _overlay;
    private readonly CaptureExporter _exporter;
    private readonly SettingsStore _settings;
    private readonly ColorHistory _colors;
    private OverlaySession? _session;
    private RedactionLayer? _redactions;
    private readonly IOcrEngine _ocr;
    /// <summary>Leitura mais lenta, que também acha títulos e texto sobre fotos.</summary>
    private readonly IOcrEngine _styled;
    private readonly SensitiveScanner _scanner;
    private readonly TranslatorFactory _translators = new();
    private readonly TranslationFlow _translation;
    /// <summary>Copiar ou salvar pedido enquanto a tradução ainda corre.</summary>
    private OverlayAction? _afterTranslation;
    /// <summary>Resultado da busca: false se ela ficou incompleta.</summary>
    private Task<bool> _scan = Task.FromResult(true);
    private bool _busy, _reading;

    public CaptureController(IScreenCapturer capturer, OverlayPresenter overlay, CaptureExporter exporter, SettingsStore settings, ColorHistory colors, IOcrEngine ocr, IOcrEngine styled, SensitiveScanner scanner)
    {
        _capturer = capturer;
        _overlay = overlay;
        _exporter = exporter;
        _settings = settings;
        _colors = colors;
        _ocr = ocr;
        _styled = styled;
        _scanner = scanner;
        _translation = new TranslationFlow(settings, _translators);
        overlay.TranslationRequested += RunTranslation;
        overlay.OriginalCorrected += _translation.Correct;
        overlay.ColorRequested += (color, format) => _ = CopyColorAsync(color, format);
        overlay.KeyPressed += OnKey;
        overlay.ActionRequested += Run;
    }

    public event Action<string>? Saved;
    public event Action<string>? Failed;
    /// <summary>O Windows não tem nenhum idioma de OCR.</summary>
    public event Action? OcrMissing;

    /// <summary>Paga o custo da primeira captura e da primeira janela antes do uso real. A imagem é descartada.</summary>
    public async Task WarmUpAsync()
    {
        if (_busy || _session is not null) return;
        _busy = true;
        try
        {
            var screen = await _capturer.CaptureAsync(MonitorEnumerator.GetMonitors());
            await _overlay.WarmUpAsync(NewSession(screen, []), new RedactionLayer(screen));
            await Task.Run(RedactionLayer.WarmUp);
        }
        catch (Exception e) { Log.Error("Aquecimento", e); }
        finally
        {
            _overlay.Close();
            _busy = false;
        }
        ReleaseMemory();
    }

    /// <param name="kind">Com Text, definir a área já copia o texto dela e fecha. Com Translation, já traduz.</param>
    public async Task StartAsync(CaptureKind kind = CaptureKind.Image)
    {
        if (_busy || _session is not null) return;
        _busy = true;
        long start = Stopwatch.GetTimestamp();
        try
        {
            var windows = WindowFinder.GetWindows();
            var screen = await _capturer.CaptureAsync(MonitorEnumerator.GetMonitors());
            double captured = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _session = NewSession(screen, windows, kind);
            _redactions = new RedactionLayer(screen, e => Log.Error("Ocultação", e));
            _session.ColorPicked += color => _ = CopyColorAsync(color, _session.ColorFormat);
            _session.Flatten = area => AnnotationRenderer.Compose(screen.Crop(area), area, _session.Annotations.Visible, _redactions);
            _session.TextNeeded += () => _ = ReadTextAsync();
            _session.ScanNeeded += () => { if (_scan.IsCompleted) _scan = ScanAsync(); };
            _session.TranslationNeeded += () => _ = TranslateAsync();
            _session.TranslationClosed += StopTranslation;
            _session.TextAreaChosen += () => _ = ExtractTextAsync();
            double visible = 0;
            await _overlay.ShowAsync(_session, _redactions, () => visible = Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            Log.Info($"Overlay visível em {visible:0} ms (captura {captured:0} ms, teclado pronto em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms)");
        }
        catch (Exception e)
        {
            Log.Error("Captura", e);
            Finish();
            Failed?.Invoke(Texts.CaptureFailed);
        }
        finally { _busy = false; }
    }

    public void Abort(string message)
    {
        _busy = false;
        Finish();
        Failed?.Invoke(message);
    }

    private void OnKey(Key key, ModifierKeys modifiers)
    {
        if (_session is not { } session || _busy) return;
        switch (key, modifiers)
        {
            case (Key.Escape, _): if (!session.Escape()) Finish(); break;
            case (Key.C, ModifierKeys.Control) when session.Palette is not null: _overlay.CopyPaletteColor(); break;
            case (Key.C, ModifierKeys.Control): Run(OverlayAction.Copy); break;
            case (Key.S, ModifierKeys.Control): Run(OverlayAction.Save); break;
            case (Key.P, ModifierKeys.Control): Run(OverlayAction.Pin); break;
            case (Key.F12, ModifierKeys.None): Run(OverlayAction.SaveAs); break;
            case (Key.Z, ModifierKeys.Control): session.Edit(a => a.Undo()); break;
            case (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift): session.Edit(a => a.Redo()); break;
            case (Key.A, ModifierKeys.Control): session.SelectAllText(); break;
            case (Key.Delete or Key.Back, _) when !session.TextMode && !session.ReviewMode: session.Edit(a => a.DeleteSelected()); break;
            case (_, ModifierKeys.None) when session.ShowToolbar && _overlay.SelectToolByKey(key): break;
            default: Nudge(session, key, modifiers); break;
        }
    }

    private void StopTranslation()
    {
        _translation.Cancel();
        _afterTranslation = null;
    }

    private async Task TranslateAsync(bool corrected = false)
    {
        if (_session is not { } session) return;
        _afterTranslation = null;
        bool done = await _translation.RunAsync(session, area => RecognizeAsync(session, area, _styled), area => HiddenImageAsync(session, area, _ => true), corrected);
        if (session != _session || _translation.IsRunning) return;
        if (_afterTranslation is not { } action) return;
        _afterTranslation = null;
        if (done) Run(action);
    }

    private void RunTranslation(TranslationAction action)
    {
        if (_session is not { } session || _busy) return;
        switch (action)
        {
            case TranslationAction.Again:
                _translation.Refresh();
                session.RequestTranslation();
                break;
            case TranslationAction.Correct: _ = TranslateAsync(corrected: true); break;
            case TranslationAction.ToggleOnImage: _translation.ToggleOnImage(session); break;
            case TranslationAction.CopyOriginal: _ = CopyTextAsync((session.Translation with { Blocks = _translation.Corrected(session.Translation.Blocks) }).Original); break;
            case TranslationAction.CopyTranslation: _ = CopyTextAsync(session.Translation.Translated); break;
            case TranslationAction.Allow when session.Translation.Detail is { } destination:
                TrySave(() => _translation.Allow(destination), session, session.RequestTranslation);
                break;
            case TranslationAction.Configure:
                bool saved = false;
                _overlay.ShowDialog(new TranslationSettingsWindow(new TranslationSettingsViewModel(_settings.Current, _translators, _overlay.OpenLink),
                    change => TrySave(() => _settings.Save(change(_settings.Current)), session, () => saved = true)));
                if (saved) session.RequestTranslation();
                break;
        }
    }

    private static void TrySave(Action save, OverlaySession session, Action then)
    {
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("Configurações de tradução", e);
            session.SetError(Texts.SettingsSaveFailed);
            return;
        }
        then();
    }

    private void Run(OverlayAction action)
    {
        if (_session is not { } session || _busy) return;
        session.Edit(a => a.FinishText());
        if (_translation.IsRunning && action is not (OverlayAction.Cancel or OverlayAction.CopyText))
        {
            // Sair agora levaria a imagem sem a tradução que foi pedida.
            _afterTranslation = action;
            return;
        }
        switch (action)
        {
            case OverlayAction.Copy when session.Text is { HasSelection: true } text: _ = CopyTextAsync(text.Text); break;
            case OverlayAction.CopyText when session.Text is { } text: _ = CopyTextAsync(text.HasSelection ? text.Text : text.Result.Text); break;
            case OverlayAction.Copy: _ = ExportAsync(CopyAsync, Texts.CopyFailed); break;
            case OverlayAction.Save: _ = ExportAsync(SaveAsync, Texts.SaveFailed); break;
            case OverlayAction.SaveAs: SaveAs(); break;
            case OverlayAction.Pin: Pin(session); break;
            case OverlayAction.Cancel: Finish(); break;
        }
    }

    private OverlaySession NewSession(FrozenScreen screen, IReadOnlyList<PixelRect> windows, CaptureKind kind = CaptureKind.Image)
    {
        var settings = _settings.Current;
        var editor = new AnnotationEditor(settings.ToolStyles, AnnotationRenderer.MeasureText);
        return new(screen, windows, NativeMethods.CursorPosition, editor, new SensitiveReview(editor, settings.EffectiveSensitiveEffect, settings.SensitiveOff)) { IsTextCapture = kind == CaptureKind.Text, IsTranslateCapture = kind == CaptureKind.Translation, LeftClick = settings.LeftClick, ColorFormat = settings.ColorFormat };
    }

    private async Task CopyColorAsync(PixelColor color, ColorFormat format)
    {
        if (_session is not { } session) return;
        var monitor = MonitorLayout.At(session.Monitors, session.Cursor);
        Finish();
        try
        {
            string text = ColorText.Format(color, format);
            await _exporter.CopyTextAsync(text);
            Toast.Show(string.Format(Texts.ColorCopied, text), color, session.Cursor, monitor);
        }
        catch (Exception e)
        {
            Log.Error("Cópia da cor", e);
            Failed?.Invoke(Texts.CopyFailed);
            return;
        }
        try { _colors.Add(color); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Histórico de cores", e); }
    }

    /// <summary>Lê a área do modo Texto. Se ela mudar durante a leitura, lê de novo.</summary>
    private async Task ReadTextAsync()
    {
        if (_reading) return;
        _reading = true;
        try
        {
            while (_session is { TextMode: true, Text: null, Selection: { } area } session)
            {
                var items = session.Annotations.Visible;
                try
                {
                    var result = await RecognizeAsync(session, area);
                    if (session.Selection == area && session.Annotations.Visible == items) session.SetText(new TextSelection(result));
                }
                catch (Exception e)
                {
                    session.LeaveModes();
                    ReportOcrFailure(session, e);
                }
            }
        }
        finally { _reading = false; }
    }

    /// <summary>Procura dados sensíveis na área. Se ela mudar no meio, procura de novo.</summary>
    private async Task<bool> ScanAsync()
    {
        bool complete = true;
        while (_session is { IsScanning: true, Selection: { } area } session)
        {
            long start = Stopwatch.GetTimestamp();
            var step = $"sensiveis:{Guid.NewGuid()}";
            complete = false;
            try
            {
                Func<Annotation, bool> include = a => a.Source is null or SensitiveKind.Manual;
                complete = await _scanner.ScanAsync(await HiddenImageAsync(session, area, include), Found);
                // A tradução muda o texto de lugar: o que está à vista também precisa ser conferido.
                if (session == _session && session.Selection == area && TranslationFlow.IsOnImage(session))
                    complete &= await _scanner.ScanAsync(await HiddenImageAsync(session, area, include, translated: true), Found);

                void Found(ScanResult r)
                {
                    if (session != _session || session.Selection != area) return;
                    var text = r.Text.Transform(1, area.X, area.Y);
                    session.Edit(_ => session.Review.Add(text, r.Detections.Select(d => d with { Bounds = OcrResult.Transform(d.Bounds, 1, area.X, area.Y) }),
                        p => MonitorLayout.At(session.Monitors, new((int)p.X, (int)p.Y)).Scale, step));
                    Log.Info($"Dados sensíveis em {area.Width}x{area.Height}: leitura em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
                }
            }
            catch (Exception e) { Log.Error("Busca de dados sensíveis", e); }
            if (session != _session) return complete;
            if (session.Selection != area) continue;
            if (!complete) session.SetError(Texts.ScanFailed);
            session.EndScan();
        }
        return complete;
    }

    /// <summary>Captura direta de texto: copia e fecha. Se falhar, a captura continua na tela.</summary>
    private async Task ExtractTextAsync()
    {
        if (_session is not { Selection: { } area } session || _busy) return;
        OcrResult result;
        _busy = true;
        try { result = await RecognizeAsync(session, area); }
        catch (Exception e)
        {
            ReportOcrFailure(session, e);
            return;
        }
        finally { _busy = false; }
        if (session != _session) return;
        if (result.Lines.Count > 0) await CopyTextAsync(result.Text);
        else
        {
            Finish();
            ShowToast(Texts.TextNone);
        }
    }

    /// <summary>Só as ocultações entram na imagem lida: setas e textos do usuário não fazem parte dela, e o que foi ocultado não pode ser reconhecido.</summary>
    private async Task<OcrResult> RecognizeAsync(OverlaySession session, PixelRect area, IOcrEngine? engine = null)
    {
        long start = Stopwatch.GetTimestamp();
        var image = await HiddenImageAsync(session, area, _ => true);
        var result = await (engine ?? _ocr).RecognizeAsync(image);
        Log.Info($"Texto de {area.Width}x{area.Height} lido em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
        return result.Transform(1, area.X, area.Y);
    }

    /// <summary>A área com as ocultações escolhidas já aplicadas.</summary>
    private async Task<PixelBuffer> HiddenImageAsync(OverlaySession session, PixelRect area, Func<Annotation, bool> include, bool translated = false)
    {
        var hidden = session.Annotations.Visible.Where(a => a.Kind.IsRedaction() && include(a) || translated && a is TranslationAnnotation).ToList();
        var redactions = _redactions!;
        var crop = await Task.Run(() => session.Screen.Crop(area));
        return hidden.Count == 0 ? crop : AnnotationRenderer.Compose(crop, area, hidden, redactions);
    }

    private void ReportOcrFailure(OverlaySession session, Exception e)
    {
        Log.Error("OCR", e);
        session.SetError(e is OcrUnavailableException ? Texts.OcrMissing : Texts.OcrFailed);
        if (e is OcrUnavailableException) OcrMissing?.Invoke();
    }

    /// <summary>Copia e fecha; se a cópia falhar, a captura volta intacta.</summary>
    private async Task CopyTextAsync(string text)
    {
        if (_session is not { } session) return;
        _busy = true;
        _overlay.Hide();
        try
        {
            await _exporter.CopyTextAsync(text);
            Finish();
            ShowToast(Texts.TextCopied);
        }
        catch (Exception e)
        {
            Log.Error("Cópia do texto", e);
            session.SetError(Texts.CopyFailed);
            await _overlay.ShowAsync(session, _redactions!);
        }
        finally { _busy = false; }
    }

    private static void ShowToast(string text)
    {
        var cursor = NativeMethods.CursorPosition;
        Toast.Show(text, null, cursor, MonitorLayout.At(MonitorEnumerator.GetMonitors(), cursor));
    }

    private void Pin(OverlaySession session)
    {
        if (session.Target is not { } area) return;
        _ = ExportAsync(image =>
        {
            new PinWindow(image, i => _ = RunOnPinAsync(() => CopyAsync(i), Texts.CopyFailed), i => _ = RunOnPinAsync(() => SaveAsync(i), Texts.SaveFailed))
                .ShowAt(new(area.X, area.Y));
            return Task.CompletedTask;
        }, Texts.PinFailed);
    }

    private async Task RunOnPinAsync(Func<Task> action, string failure)
    {
        try { await action(); }
        catch (Exception e)
        {
            Log.Error("Janela fixada", e);
            Failed?.Invoke(failure);
        }
    }

    private static void Nudge(OverlaySession session, Key key, ModifierKeys modifiers)
    {
        var (dx, dy) = key switch
        {
            Key.Left => (-1, 0),
            Key.Right => (1, 0),
            Key.Up => (0, -1),
            Key.Down => (0, 1),
            _ => (0, 0),
        };
        if (dx == 0 && dy == 0) return;
        int step = modifiers.HasFlag(ModifierKeys.Control) ? 10 : 1;
        if (modifiers.HasFlag(ModifierKeys.Shift)) session.NudgeSize(dx * step, dy * step);
        else session.Nudge(dx * step, dy * step);
    }

    private async Task CopyAsync(PixelBuffer image)
    {
        await _exporter.CopyAsync(image);
        if (_settings.Current.SaveOnCopy) await AlsoAsync(async () => NotifySaved(await _exporter.SaveAsync(image)), Texts.CopiedNotSaved);
    }

    private async Task SaveAsync(PixelBuffer image)
    {
        string path = await _exporter.SaveAsync(image);
        if (_settings.Current.CopyOnSave) await AlsoAsync(() => _exporter.CopyAsync(image), Texts.SavedNotCopied);
        NotifySaved(path);
    }

    private void NotifySaved(string path)
    {
        if (_settings.Current.NotifySaved) Saved?.Invoke(path);
    }

    /// <summary>A segunda parte de concluir. O que foi pedido já deu certo, então a falha dela só gera um aviso.</summary>
    private async Task AlsoAsync(Func<Task> action, string failure)
    {
        try { await action(); }
        catch (Exception e)
        {
            Log.Error("Concluir captura", e);
            Failed?.Invoke(failure);
        }
    }

    private void SaveAs()
    {
        var png = $"{Texts.PngFiles}|*.png";
        var jpg = $"{Texts.JpegFiles}|*.jpg;*.jpeg";
        var webp = $"{Texts.WebpFiles}|*.webp";
        var dialog = new SaveFileDialog
        {
            FileName = _exporter.SuggestedName,
            Filter = $"{png}|{jpg}|{webp}",
            FilterIndex = (int)_exporter.PreferredFormat + 1,
            AddExtension = true,
            DefaultExt = ImageExporter.Extension(_exporter.PreferredFormat),
        };
        if (Directory.Exists(_exporter.SuggestedFolder)) dialog.InitialDirectory = _exporter.SuggestedFolder;
        bool accepted;
        try { accepted = _overlay.ShowDialog(dialog); }
        catch (Exception e)
        {
            Log.Error("Janela Salvar como", e);
            _session?.SetError(Texts.SaveFailed);
            return;
        }
        if (accepted)
            _ = ExportAsync(async image =>
            {
                await _exporter.SaveToAsync(image, dialog.FileName);
                if (_settings.Current.CopyOnSave) await AlsoAsync(() => _exporter.CopyAsync(image), Texts.SavedNotCopied);
                NotifySaved(dialog.FileName);
            }, Texts.SaveFailed);
    }

    /// <summary>Esconde o overlay na hora; se a ação falhar, ele volta com a captura intacta.</summary>
    private async Task ExportAsync(Func<PixelBuffer, Task> export, string failure)
    {
        if (_session is not { Target: { } area } session) return;
        _busy = true;
        session.CancelPointer();
        if (session.IsScanning)
        {
            // Sair antes do fim da busca, ou sem avisar que ela falhou, poderia deixar um dado exposto.
            bool complete = await _scan;
            if (session != _session || !complete)
            {
                _busy = false;
                return;
            }
        }
        _overlay.Hide();
        try
        {
            long start = Stopwatch.GetTimestamp();
            var crop = await Task.Run(() => session.Screen.Crop(area));
            await export(AnnotationRenderer.Compose(crop, area, session.Annotations.Visible, _redactions!));
            Log.Info($"Exportação de {area.Width}x{area.Height} em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
            Finish();
        }
        catch (Exception e)
        {
            Log.Error("Exportação", e);
            session.SetError(failure);
            await _overlay.ShowAsync(session, _redactions!);
        }
        finally { _busy = false; }
    }

    private void Finish()
    {
        _overlay.Close();
        if (_session is { } session) Remember(session);
        _translation.Forget();
        _afterTranslation = null;
        _session = null;
        _redactions = null;
        ReleaseMemory();
    }

    private void Remember(OverlaySession session)
    {
        var (styles, effect) = (session.Annotations.Styles, session.Review.Effect);
        var changed = styles.Where(s => s.Value != (_settings.Current.ToolStyles.GetValueOrDefault(s.Key) ?? ToolStyle.DefaultFor(s.Key))).ToList();
        if (changed.Count == 0 && effect == _settings.Current.EffectiveSensitiveEffect) return;
        try { _settings.Save(_settings.Current with { ToolStyles = new(styles), SensitiveEffect = effect }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Estilos das ferramentas", e); }
    }

    /// <summary>As imagens somam dezenas de MB; sem isto o coletor poderia demorar a devolvê-las com o app ocioso.</summary>
    private void ReleaseMemory() => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Task.Run(() =>
    {
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        _capturer.Trim();
    }));
}
