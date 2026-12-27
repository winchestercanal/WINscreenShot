using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WINsnap.App.Overlay.Toolbar;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Geometry;
using WINsnap.Core.Overlay;
using WINsnap.Imaging;
using WINsnap.Imaging.Redaction;

namespace WINsnap.App.Overlay;

/// <summary>Mantém uma janela por monitor, reutilizada entre capturas.</summary>
public sealed class OverlayPresenter
{
    private readonly List<OverlayWindow> _windows = [];
    private int _active;
    private ToolbarViewModel? _toolbar;
    private OverlaySession? _session;

    public event Action<Key, ModifierKeys>? KeyPressed;
    public event Action<OverlayAction>? ActionRequested;

    /// <returns>false se a tecla não aciona nenhuma ferramenta.</returns>
    public bool SelectToolByKey(Key key) => _toolbar?.SelectByKey(key) == true;

    /// <param name="visible">Chamado assim que a tela congelada aparece, antes da troca de foco.</param>
    public async Task ShowAsync(OverlaySession session, RedactionLayer redactions, Action? visible = null)
    {
        await RenderCloakedAsync(session, redactions);
        for (int i = 0; i < _active; i++) _windows[i].SetCloaked(false);
        visible?.Invoke();
        var focus = MonitorLayout.At(session.Monitors, session.Cursor);
        ActiveWindow(focus).TakeFocus();
    }

    /// <summary>Renderiza uma vez sem nunca aparecer.</summary>
    public Task WarmUpAsync(OverlaySession session, RedactionLayer redactions) => RenderCloakedAsync(session, redactions);

    private async Task RenderCloakedAsync(OverlaySession session, RedactionLayer redactions)
    {
        while (_windows.Count < session.Screen.Frames.Count)
        {
            var window = new OverlayWindow();
            window.KeyPressed += (k, m) => KeyPressed?.Invoke(k, m);
            _windows.Add(window);
        }
        _active = session.Screen.Frames.Count;
        if (_session != session)
        {
            _session = session;
            var toolbar = _toolbar = new ToolbarViewModel(session, a => ActionRequested?.Invoke(a));
            session.Changed += toolbar.Refresh;
        }
        var frames = session.Screen.Frames;
        var images = await Task.WhenAll(frames.Select(f => Task.Run(() => ImageExporter.ToBitmapSource(f.Pixels))));
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < _active; i++) _windows[i].Attach(session, redactions, _toolbar!, frames[i], images[i]);
        double attached = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        await FramePresentedAsync();
        Log.Info($"Janelas preparadas em {attached:0} ms, desenhadas em {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0} ms");
    }

    /// <summary>Espera o WPF compor o novo conteúdo, para nunca piscar a captura anterior.</summary>
    private static async Task FramePresentedAsync()
    {
        await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
        var done = new TaskCompletionSource();
        int ticks = 0;
        void OnRendering(object? s, EventArgs e)
        {
            if (++ticks < 2) return;
            CompositionTarget.Rendering -= OnRendering;
            done.SetResult();
        }
        CompositionTarget.Rendering += OnRendering;
        await done.Task;
    }

    public bool ShowDialog(CommonDialog dialog) =>
        dialog.ShowDialog(_windows.Take(_active).FirstOrDefault(w => w.IsActive) ?? _windows[0]) == true;

    public void Hide()
    {
        foreach (var w in _windows) w.Conceal();
    }

    public void Close()
    {
        foreach (var w in _windows)
        {
            w.Conceal();
            w.Detach();
        }
        _toolbar = null;
        _session = null;
    }

    private OverlayWindow ActiveWindow(MonitorInfo monitor) => _windows.Take(_active).First(w => w.Monitor == monitor);
}
