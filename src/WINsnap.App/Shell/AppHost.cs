using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WINsnap.App.Hotkey;
using WINsnap.App.Overlay;
using WINsnap.App.Resources;
using WINsnap.App.Services;
using WINsnap.Capture;
using WINsnap.Core;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Settings;

namespace WINsnap.App.Shell;

/// <summary>Monta os serviços e liga a bandeja e os atalhos às ações.</summary>
public sealed class AppHost : IDisposable
{
    private const int CaptureHotkeyId = 1;
    /// <summary>Tempo para o menu ou a área oculta da bandeja sumirem antes de congelar a tela.</summary>
    private static readonly TimeSpan TrayDelay = TimeSpan.FromMilliseconds(300);

    private readonly SettingsStore _settings;
    private readonly MessageWindow _messages = new();
    private readonly TrayIcon _tray;
    private readonly GlobalHotkey _hotkey;
    private readonly ScreenCapturer _capturer = new();
    private readonly CaptureController _controller;
    private HotkeyWindow? _hotkeyWindow;

    public AppHost(SettingsStore settings)
    {
        _settings = settings;
        _settings.Load();
        _tray = new TrayIcon(_messages);
        _hotkey = new GlobalHotkey(_messages, CaptureHotkeyId);
        var exporter = new CaptureExporter(new ClipboardService(_messages.Handle), () => _settings.Current);
        _controller = new CaptureController(_capturer, new OverlayPresenter(), exporter, _settings);
        _controller.Saved += path => _tray.ShowMessage(string.Format(Texts.SavedTo, path), false, () => ShowInExplorer(path));
        _controller.Failed += message => _tray.ShowMessage(message, true);
        _hotkey.Pressed += () => _ = _controller.StartAsync();
        _tray.Activated += () => _ = CaptureFromTrayAsync();
        _tray.MenuRequested += ShowMenu;
    }

    public async Task StartAsync()
    {
        var gesture = _settings.Current.EffectiveCaptureHotkey;
        if (_hotkey.Register(gesture)) UpdateTip(gesture);
        else
        {
            _tray.Tip = AppInfo.Name;
            _tray.ShowMessage(string.Format(Texts.HotkeyInUse, gesture), true, ChangeHotkey);
        }
        await _capturer.InitializeAsync();
        await _controller.WarmUpAsync();
    }

    public void RecoverFromError() => _controller.Abort(Texts.UnexpectedError);

    private async Task CaptureFromTrayAsync()
    {
        await Task.Delay(TrayDelay);
        await _controller.StartAsync();
    }

    private void UpdateTip(HotkeyGesture gesture) => _tray.Tip = $"{AppInfo.Name} ({gesture})";

    private void ShowMenu()
    {
        var autoStart = new MenuItem { Header = Texts.MenuAutoStart, IsCheckable = true, IsChecked = AutoStart.IsEnabled };
        autoStart.Click += (_, _) => TryRun(() => AutoStart.IsEnabled = autoStart.IsChecked, Texts.AutoStartFailed);
        var menu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
            Items =
            {
                Item(Texts.MenuCapture, () => _ = CaptureFromTrayAsync(), _settings.Current.EffectiveCaptureHotkey.ToString()),
                new Separator(),
                Item(Texts.MenuChangeHotkey, ChangeHotkey),
                Item(Texts.MenuOpenFolder, OpenFolder),
                autoStart,
                new Separator(),
                Item(Texts.MenuExit, () => Application.Current.Shutdown()),
            },
        };
        NativeMethods.SetForegroundWindow(_messages.Handle); // sem isso o menu não fecha ao clicar fora
        menu.IsOpen = true;
    }

    private static MenuItem Item(string header, Action action, string gesture = "")
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture };
        item.Click += (_, _) => action();
        return item;
    }

    private void ChangeHotkey()
    {
        if (_hotkeyWindow is not null) { _hotkeyWindow.Activate(); return; }
        var current = _settings.Current.EffectiveCaptureHotkey;
        _hotkey.Unregister(); // senão o próprio app engole a combinação digitada
        var vm = new HotkeyViewModel(current, _hotkey.Register, PrintScreenSetting.IsUsedBySnippingTool, () => Open(PrintScreenSetting.SettingsUri));
        _hotkeyWindow = new HotkeyWindow(vm);
        _hotkeyWindow.Closed += (_, _) =>
        {
            _hotkeyWindow = null;
            if (vm.Accepted is { } g)
            {
                UpdateTip(g);
                TryRun(() => _settings.Save(_settings.Current with { CaptureHotkey = g.ToString() }), Texts.SettingsSaveFailed);
            }
            else _hotkey.Register(current);
        };
        _hotkeyWindow.Show();
        _hotkeyWindow.Activate();
    }

    private void OpenFolder() => TryRun(() =>
    {
        Directory.CreateDirectory(_settings.Current.EffectiveSaveFolder);
        Open(_settings.Current.EffectiveSaveFolder);
    }, Texts.OpenFolderFailed);

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    private static void ShowInExplorer(string path) => Process.Start("explorer.exe", $"/select,\"{path}\"").Dispose();

    private void TryRun(Action action, string failure)
    {
        try { action(); }
        catch (Exception e)
        {
            Log.Error(failure, e);
            _tray.ShowMessage(failure, true);
        }
    }

    public void Dispose()
    {
        _hotkey.Dispose();
        _tray.Dispose();
        _capturer.Dispose();
        _messages.Dispose();
    }
}
