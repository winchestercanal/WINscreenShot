using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using WINscreenShot.App.Hotkey;
using WINscreenShot.App.OcrLanguages;
using WINscreenShot.App.Overlay;
using WINscreenShot.App.Resources;
using WINscreenShot.App.Overlay.Toolbar;
using WINscreenShot.App.Sensitive;
using WINscreenShot.App.Services;
using WINscreenShot.App.Settings;
using WINscreenShot.App.Translation;
using WINscreenShot.Capture;
using WINscreenShot.Core;
using WINscreenShot.Core.Colors;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Settings;
using WINscreenShot.Ocr;
using WINscreenShot.Translation;

namespace WINscreenShot.App.Shell;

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
    private readonly ColorHistory _colors = new(AppPaths.Data);
    private SettingsWindow? _settingsWindow;
    private readonly ScreenCapturer _capturer = new();
    private readonly CaptureController _controller;

    public AppHost(SettingsStore settings)
    {
        _settings = settings;
        _settings.Load();
        ApplyTheme();
        _tray = new TrayIcon(_messages);
        _capture = new(new(_messages, 1), Texts.HotkeyTitle, s => s.EffectiveCaptureHotkey, (s, g) => s with { CaptureHotkey = g });
        _text = new(new(_messages, 2), Texts.TextHotkeyTitle, s => s.EffectiveTextHotkey, (s, g) => s with { TextHotkey = g });
        _translate = new(new(_messages, 3), Texts.TranslateHotkeyTitle, s => s.EffectiveTranslateHotkey, (s, g) => s with { TranslateHotkey = g });
        _shortcuts = [_capture, _text, _translate];
        var exporter = new CaptureExporter(new ClipboardService(_messages.Handle), () => _settings.Current);
        _controller = new CaptureController(_capturer, new OverlayPresenter(_settings, _colors), exporter, _settings, _colors, _ocr, new StyledTextReader(_ocr, _precise), new SensitiveScanner(_ocr, _precise, () => _settings.Current));
        _controller.OcrMissing += () => _tray.ShowMessage(Texts.OcrMissing, true, () => ShowSettings<OcrLanguagesViewModel>());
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
        RegisterShortcuts();
        await _capturer.InitializeAsync();
        await _controller.WarmUpAsync();
    }

    private void RegisterShortcuts()
    {
        foreach (var s in _shortcuts) s.Hotkey.Unregister();
        foreach (var s in _shortcuts)
        {
            var gesture = s.Get(_settings.Current);
            if (!s.Hotkey.Register(gesture)) _tray.ShowMessage(string.Format(Texts.HotkeyInUse, gesture), true, () => ShowSettings<ShortcutsPage>());
            else if (s == _capture) UpdateTip(gesture);
        }
    }

    private void ApplyTheme()
    {
        var theme = _settings.Current.Theme;
        BarTheme.Choice = theme;
        Application.Current.ThemeMode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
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
        var menu = new ContextMenu
        {
            Placement = PlacementMode.MousePoint,
            Items =
            {
                Item(Texts.MenuCapture, () => _ = CaptureFromTrayAsync(), _settings.Current.EffectiveCaptureHotkey.ToString()),
                Item(Texts.MenuCaptureText, () => _ = CaptureFromTrayAsync(CaptureKind.Text), _settings.Current.EffectiveTextHotkey.ToString()),
                Item(Texts.MenuTranslate, () => _ = CaptureFromTrayAsync(CaptureKind.Translation), _settings.Current.EffectiveTranslateHotkey.ToString()),
                new Separator(),
                Item(Texts.MenuOpenFolder, OpenFolder),
                Item(Texts.MenuSettings, ShowSettings<GeneralPage>),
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

    /// <typeparam name="TPage">A página que abre primeiro.</typeparam>
    private void ShowSettings<TPage>() where TPage : ISettingsPage
    {
        if (_settingsWindow is { } open)
        {
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }
        var current = _settings.Current;
        IReadOnlyList<ISettingsPage> pages =
        [
            new GeneralPage(current, AutoStart.IsEnabled, on => TryRun(() => AutoStart.IsEnabled = on, Texts.AutoStartFailed)),
            new ShortcutsPage([.. _shortcuts.Select(s => new ShortcutRow(s.Title, s.Get(current), s.Set))], PickHotkey),
            new SavingPage(current, PickFolder),
            new ColorsPage(current, _colors.Items.Count > 0, () => TryRun(_colors.Clear, Texts.SettingsSaveFailed)),
            new SensitiveSettingsViewModel(current),
            new OcrLanguagesViewModel(_ocr),
            new TranslationSettingsViewModel(current, new TranslatorFactory(), Open),
            new AboutPage(typeof(AppHost).Assembly.GetName().Version!.ToString(3), target => TryRun(() => Open(target), Texts.OpenFolderFailed), link => TryRun(() => Open(link), Texts.OpenLinkFailed)),
        ];
        var vm = new SettingsViewModel(pages, SaveSettings) { Selected = pages.OfType<TPage>().First() };
        _settingsWindow = new SettingsWindow(vm);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void SaveSettings(Func<AppSettings, AppSettings> change) => TryRun(() =>
    {
        var before = _settings.Current;
        _settings.Save(change(before));
        if (_shortcuts.Any(s => s.Get(before) != s.Get(_settings.Current))) RegisterShortcuts();
        if (before.Theme != _settings.Current.Theme) ApplyTheme();
    }, Texts.SettingsSaveFailed);

    private HotkeyGesture? PickHotkey(string title, HotkeyGesture current, IReadOnlyList<HotkeyGesture> others)
    {
        // Todos saem do ar, senão o próprio app engole a combinação digitada.
        foreach (var s in _shortcuts) s.Hotkey.Unregister();
        try
        {
            // Registrar aqui só confere se a combinação está livre; ela passa a valer ao salvar.
            var vm = new HotkeyViewModel(current, g => !others.Contains(g) && _capture.Hotkey.Register(g), PrintScreenSetting.IsUsedBySnippingTool, () => Open(PrintScreenSetting.SettingsUri));
            new HotkeyWindow(vm) { Title = title, Owner = _settingsWindow, WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog();
            return vm.Accepted;
        }
        finally { RegisterShortcuts(); }
    }

    private string? PickFolder(string current)
    {
        var dialog = new OpenFolderDialog { Title = Texts.SaveFolderLabel };
        if (Directory.Exists(current)) dialog.InitialDirectory = current;
        return dialog.ShowDialog(_settingsWindow) == true ? dialog.FolderName : null;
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
