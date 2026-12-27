using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using WINsnap.App.Resources;
using WINsnap.App.Services;
using WINsnap.Capture;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Imaging;
using WINsnap.Core.Overlay;
using WINsnap.Core.Settings;

namespace WINsnap.App.Overlay;

/// <summary>Conduz uma captura: congelar, mostrar o overlay, executar a ação e liberar a memória.</summary>
public sealed class CaptureController
{
    private readonly IScreenCapturer _capturer;
    private readonly OverlayPresenter _overlay;
    private readonly CaptureExporter _exporter;
    private OverlaySession? _session;
    private bool _busy;

    public CaptureController(IScreenCapturer capturer, OverlayPresenter overlay, CaptureExporter exporter)
    {
        _capturer = capturer;
        _overlay = overlay;
        _exporter = exporter;
        overlay.KeyPressed += OnKey;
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
            await _overlay.WarmUpAsync(new OverlaySession(screen, [], NativeMethods.CursorPosition));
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
            _session = new OverlaySession(screen, windows, NativeMethods.CursorPosition);
            double visible = 0;
            await _overlay.ShowAsync(_session, () => visible = Stopwatch.GetElapsedTime(start).TotalMilliseconds);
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
            case (Key.Escape, _): if (!session.CancelPointer()) Finish(); break;
            case (Key.C, ModifierKeys.Control): _ = ExportAsync(_exporter.CopyAsync, Texts.CopyFailed); break;
            case (Key.S, ModifierKeys.Control): _ = ExportAsync(SaveAsync, Texts.SaveFailed); break;
            case (Key.F12, ModifierKeys.None): SaveAs(); break;
            default: Nudge(session, key, modifiers); break;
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
            await export(await Task.Run(() => session.Screen.Crop(area)));
            Log.Info($"Exportação de {area.Width}x{area.Height} em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
            Finish();
        }
        catch (Exception e)
        {
            Log.Error("Exportação", e);
            session.SetError(failure);
            await _overlay.ShowAsync(session);
        }
        finally { _busy = false; }
    }

    private void Finish()
    {
        _overlay.Close();
        _session = null;
        ReleaseMemory();
    }

    /// <summary>As imagens somam dezenas de MB; sem isto o coletor poderia demorar a devolvê-las com o app ocioso.</summary>
    private static void ReleaseMemory() => Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Task.Run(() =>
    {
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    }));
}
