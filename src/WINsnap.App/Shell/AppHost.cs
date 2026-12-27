using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WINsnap.App.Hotkey;
using WINsnap.App.OcrLanguages;
using WINsnap.App.Overlay;
using WINsnap.App.Resources;
using WINsnap.App.Sensitive;
using WINsnap.App.Services;
using WINsnap.App.Translation;
using WINsnap.Capture;
using WINsnap.Core;
using WINsnap.Core.Diagnostics;
using WINsnap.Core.Settings;
using WINsnap.Ocr;
using WINsnap.Translation;

namespace WINsnap.App.Shell;

/// <summary>Monta os serviços e liga a bandeja e os atalhos às ações.</summary>
public sealed class AppHost : IDisposable
{
    /// <summary>Um atalho global: o título da janela que o altera e onde ele fica nas configurações.</summary>
    private sealed record Shortcut(GlobalHotkey Hotkey, string Title, Func<AppSettings, HotkeyGesture> Get, Func<AppSettings, string, AppSettings> Set);

    /// <summary>Tempo para o menu ou a área oculta da bandeja sumirem antes de congelar a tela.</summary>
    private static readonly TimeSpan TrayDelay = TimeSpan.FromMilliseconds(300);

    private readonly SettingsStore _settings;
    private readonly MessageWindow _messages = new();
    private readonly TrayIcon _tray;
    private readonly Shortcut _capture, _text, _translate;
    private readonly Shortcut[] _shortcuts;
    private readonly WindowsOcrEngine _ocr = new();
    private readonly PaddleOcrEngine _precise = new();
    private OcrLanguagesWindow? _languagesWindow;
    private SensitiveSettingsWindow? _sensitiveWindow;
    private TranslationSettingsWindow? _translationWindow;
    private readonly ScreenCapturer _capturer = new();
    private readonly CaptureController _controller;
    private HotkeyWindow? _hotkeyWindow;

    public AppHost(SettingsStore settings)
    {
        _settings = settings;
        _settings.Load();
        _tray = new TrayIcon(_messages);
        _capture = new(new(_messages, 1), Texts.HotkeyTitle, s => s.EffectiveCaptureHotkey, (s, g) => s with { CaptureHotkey = g });
        _text = new(new(_messages, 2), Texts.TextHotkeyTitle, s => s.EffectiveTextHotkey, (s, g) => s with { TextHotkey = g });
        _translate = new(new(_messages, 3), Texts.TranslateHotkeyTitle, s => s.EffectiveTranslateHotkey, (s, g) => s with { TranslateHotkey = g });
        _shortcuts = [_capture, _text, _translate];
        var exporter = new CaptureExporter(new ClipboardService(_messages.Handle), () => _settings.Current);
        _controller = new CaptureController(_capturer, new OverlayPresenter(_settings), exporter, _settings, _ocr, new StyledTextReader(_ocr, _precise), new SensitiveScanner(_ocr, _precise, () => _settings.Current));
        _controller.OcrMissing += () => _tray.ShowMessage(Texts.OcrMissing, true, ShowLanguages);
        _controller.Saved += path => _tray.ShowMessage(string.Format(Texts.SavedTo, path), false, () => ShowInExplorer(path));
        _controller.Failed += message => _tray.ShowMessage(message, true);
        _capture.Hotkey.Pressed += () => _ = _controller.StartAsync();
        _text.Hotkey.Pressed += () => _ = _controller.StartAsync(CaptureKind.Text);
        _translate.Hotkey.Pressed += () => _ = _controller.StartAsync(CaptureKind.Translation);
        _tray.Activated += () => _ = CaptureFromTrayAsync();
        _tray.MenuRequested += ShowMenu;
    }

    public async Task StartAsync()
    {
        _tray.Tip = AppInfo.Name;
        foreach (var s in _shortcuts)
        {
            var gesture = s.Get(_settings.Current);
            if (!s.Hotkey.Register(gesture)) _tray.ShowMessage(string.Format(Texts.HotkeyInUse, gesture), true, () => ChangeHotkey(s));
            else if (s == _capture) UpdateTip(gesture);
        }
        await _capturer.InitializeAsync();
        await _controller.WarmUpAsync();
    }

    public void RecoverFromError() => _controller.Abort(Texts.UnexpectedError);

    private async Task CaptureFromTrayAsync(CaptureKind kind = CaptureKind.Image)
    {
        await Task.Delay(TrayDelay);
        await _controller.StartAsync(kind);
    }

    private void UpdateTip(HotkeyGesture gesture) => _tray.Tip = $"{AppInfo.Name} ({gesture})";

    private void ShowMenu()
    {
        var autoStart = new MenuItem { Header = Texts.MenuAutoStart, IsCheckable = true, IsChecked = AutoStart.IsEnabled };
        autoStart.Click += (_, _) => TryRun(() => AutoStart.IsEnabled = autoStart.IsChecked, Texts.AutoStartFailed);
        var shortcuts = new MenuItem { Header = Texts.MenuShortcuts };
        foreach (var s in _shortcuts) shortcuts.Items.Add(Item(s.Title, () => ChangeHotkey(s), s.Get(_settings.Current).ToString()));
        var menu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
            Items =
            {
                Item(Texts.MenuCapture, () => _ = CaptureFromTrayAsync(), _settings.Current.EffectiveCaptureHotkey.ToString()),
                Item(Texts.MenuCaptureText, () => _ = CaptureFromTrayAsync(CaptureKind.Text), _settings.Current.EffectiveTextHotkey.ToString()),
                Item(Texts.MenuTranslate, () => _ = CaptureFromTrayAsync(CaptureKind.Translation), _settings.Current.EffectiveTranslateHotkey.ToString()),
                new Separator(),
                shortcuts,
                Item(Texts.MenuTranslation, ShowTranslationSettings),
                Item(Texts.MenuSensitive, ShowSensitiveSettings),
                Item(Texts.MenuOcrLanguages, ShowLanguages),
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

    private void ChangeHotkey(Shortcut shortcut)
    {
        if (_hotkeyWindow is not null) { _hotkeyWindow.Activate(); return; }
        // Todos saem do ar, senão o próprio app engole a combinação digitada.
        foreach (var s in _shortcuts) s.Hotkey.Unregister();
        var current = shortcut.Get(_settings.Current);
        var others = _shortcuts.Where(s => s != shortcut).ToDictionary(s => s, s => s.Get(_settings.Current));
        var vm = new HotkeyViewModel(current, g => !others.ContainsValue(g) && shortcut.Hotkey.Register(g), PrintScreenSetting.IsUsedBySnippingTool, () => Open(PrintScreenSetting.SettingsUri));
        _hotkeyWindow = new HotkeyWindow(vm) { Title = shortcut.Title };
        _hotkeyWindow.Closed += (_, _) =>
        {
            _hotkeyWindow = null;
            if (vm.Accepted is { } g) TryRun(() => _settings.Save(shortcut.Set(_settings.Current, g.ToString())), Texts.SettingsSaveFailed);
            else shortcut.Hotkey.Register(current);
            foreach (var (other, gesture) in others) other.Hotkey.Register(gesture);
            UpdateTip(_settings.Current.EffectiveCaptureHotkey);
        };
        _hotkeyWindow.Show();
        _hotkeyWindow.Activate();
    }

    private void ShowSensitiveSettings()
    {
        if (_sensitiveWindow is not null) { _sensitiveWindow.Activate(); return; }
        _sensitiveWindow = new SensitiveSettingsWindow(new SensitiveSettingsViewModel(_settings.Current,
            change => TryRun(() => _settings.Save(change(_settings.Current)), Texts.SettingsSaveFailed)));
        _sensitiveWindow.Closed += (_, _) => _sensitiveWindow = null;
        _sensitiveWindow.Show();
        _sensitiveWindow.Activate();
    }

    private void ShowTranslationSettings()
    {
        if (_translationWindow is not null) { _translationWindow.Activate(); return; }
        _translationWindow = new TranslationSettingsWindow(new TranslationSettingsViewModel(_settings.Current, new TranslatorFactory(),
            change => TryRun(() => _settings.Save(change(_settings.Current)), Texts.SettingsSaveFailed), Open));
        _translationWindow.Closed += (_, _) => _translationWindow = null;
        _translationWindow.Show();
        _translationWindow.Activate();
    }

    private void ShowLanguages()
    {
        if (_languagesWindow is not null) { _languagesWindow.Activate(); return; }
        _languagesWindow = new OcrLanguagesWindow(new OcrLanguagesViewModel(_ocr));
        _languagesWindow.Closed += (_, _) => _languagesWindow = null;
        _languagesWindow.Show();
        _languagesWindow.Activate();
    }

    private void OpenFolder() => TryRun(() =>
    {
        Directory.CreateDirectory(_settings.Current.EffectiveSaveFolder);
        Open(_settings.Current.EffectiveSaveFolder);
    }, Texts.OpenFolderFailed);

    internal static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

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
        foreach (var s in _shortcuts) s.Hotkey.Dispose();
        _tray.Dispose();
        _capturer.Dispose();
        _messages.Dispose();
    }
}
