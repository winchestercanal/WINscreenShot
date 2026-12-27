using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WINsnap.App.Resources;
using WINsnap.App.Services;
using WINsnap.App.Shell;
using WINsnap.Capture;
using WINsnap.Core.Annotations;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;
using WINsnap.Core.Overlay;
using WINsnap.Core.Settings;
using WINsnap.Imaging;
using WINsnap.Imaging.Redaction;

namespace WINsnap.App.Overlay;

/// <summary>Conduz uma captura: congelar, mostrar o overlay, executar a ação e liberar a memória.</summary>
public sealed class CaptureController
{
    private readonly IScreenCapturer _capturer;
    private readonly OverlayPresenter _overlay;
    private readonly CaptureExporter _exporter;
    private readonly SettingsStore _settings;
    private OverlaySession? _session;
    private RedactionLayer? _redactions;
    private bool _busy;

    public CaptureController(IScreenCapturer capturer, OverlayPresenter overlay, CaptureExporter exporter, SettingsStore settings)
    {
        _capturer = capturer;
        _overlay = overlay;
        _exporter = exporter;
        _settings = settings;
        overlay.KeyPressed += OnKey;
        overlay.ActionRequested += Run;
    }

    public event Action<string>? Saved;
    public event Action<string>? Failed;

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

    public async Task StartAsync()
    {
        if (_busy || _session is not null) return;
        _busy = true;
        long start = Stopwatch.GetTimestamp();
        try
        {
            var windows = WindowFinder.GetWindows();
            var screen = await _capturer.CaptureAsync(MonitorEnumerator.GetMonitors());
            double captured = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            _session = NewSession(screen, windows);
            _redactions = new RedactionLayer(screen, e => Log.Error("Ocultação", e));
            _session.ColorPicked += color => _ = CopyColorAsync(color);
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
            case (Key.C, ModifierKeys.Control): Run(OverlayAction.Copy); break;
            case (Key.S, ModifierKeys.Control): Run(OverlayAction.Save); break;
            case (Key.P, ModifierKeys.Control): Run(OverlayAction.Pin); break;
            case (Key.F12, ModifierKeys.None): Run(OverlayAction.SaveAs); break;
            case (Key.Z, ModifierKeys.Control): session.Edit(a => a.Undo()); break;
            case (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift): session.Edit(a => a.Redo()); break;
            case (Key.Delete or Key.Back, _): session.Edit(a => a.DeleteSelected()); break;
            case (_, ModifierKeys.None) when session.ShowToolbar && _overlay.SelectToolByKey(key): break;
            default: Nudge(session, key, modifiers); break;
        }
    }

    private void Run(OverlayAction action)
    {
        if (_session is not { } session || _busy) return;
        session.Edit(a => a.FinishText());
        switch (action)
        {
            case OverlayAction.Copy: _ = ExportAsync(_exporter.CopyAsync, Texts.CopyFailed); break;
            case OverlayAction.Save: _ = ExportAsync(SaveAsync, Texts.SaveFailed); break;
            case OverlayAction.SaveAs: SaveAs(); break;
            case OverlayAction.Pin: Pin(session); break;
            case OverlayAction.Cancel: Finish(); break;
        }
    }

    private OverlaySession NewSession(FrozenScreen screen, IReadOnlyList<PixelRect> windows) =>
        new(screen, windows, NativeMethods.CursorPosition, new AnnotationEditor(_settings.Current.ToolStyles, AnnotationRenderer.MeasureText));

    private async Task CopyColorAsync(PixelColor color)
    {
        if (_session is not { } session) return;
        var monitor = MonitorLayout.At(session.Monitors, session.Cursor);
        Finish();
        try
        {
            await _exporter.CopyTextAsync(color.ToString());
            ColorToast.Show(color, session.Cursor, monitor);
        }
        catch (Exception e)
        {
            Log.Error("Cópia da cor", e);
            Failed?.Invoke(Texts.CopyFailed);
        }
    }

    private void Pin(OverlaySession session)
    {
        if (session.Target is not { } area) return;
        _ = ExportAsync(image =>
        {
            new PinWindow(image, i => _ = RunOnPinAsync(() => _exporter.CopyAsync(i), Texts.CopyFailed), i => _ = RunOnPinAsync(() => SaveAsync(i), Texts.SaveFailed))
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

    private async Task SaveAsync(PixelBuffer image) => Saved?.Invoke(await _exporter.SaveAsync(image));

    private void SaveAs()
    {
        var png = $"{Texts.PngFiles}|*.png";
        var jpg = $"{Texts.JpegFiles}|*.jpg;*.jpeg";
        var dialog = new SaveFileDialog
        {
            FileName = _exporter.SuggestedName,
            Filter = $"{png}|{jpg}",
            FilterIndex = _exporter.PreferredFormat == ImageFormat.Jpeg ? 2 : 1,
            AddExtension = true,
            DefaultExt = "png",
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
                Saved?.Invoke(dialog.FileName);
            }, Texts.SaveFailed);
    }

    /// <summary>Esconde o overlay na hora; se a ação falhar, ele volta com a captura intacta.</summary>
    private async Task ExportAsync(Func<PixelBuffer, Task> export, string failure)
    {
        if (_session is not { Target: { } area } session) return;
        _busy = true;
        session.CancelPointer();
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
        if (_session is { } session) RememberStyles(session.Annotations.Styles);
        _session = null;
        _redactions = null;
        ReleaseMemory();
    }

    private void RememberStyles(IReadOnlyDictionary<ToolKind, ToolStyle> styles)
    {
        var changed = styles.Where(s => s.Value != (_settings.Current.ToolStyles.GetValueOrDefault(s.Key) ?? ToolStyle.DefaultFor(s.Key))).ToList();
        if (changed.Count == 0) return;
        try { _settings.Save(_settings.Current with { ToolStyles = new(styles) }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error("Estilos das ferramentas", e); }
    }

    /// <summary>As imagens somam dezenas de MB; sem isto o coletor poderia demorar a devolvê-las com o app ocioso.</summary>
    private static void ReleaseMemory() => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Task.Run(() =>
    {
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }));
}
