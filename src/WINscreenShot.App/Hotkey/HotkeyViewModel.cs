using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WINscreenShot.App.Resources;
using WINscreenShot.Core.Settings;

namespace WINscreenShot.App.Hotkey;

/// <param name="register">Tenta registrar o atalho e informa se deu certo.</param>
public sealed partial class HotkeyViewModel(
    HotkeyGesture current, Func<HotkeyGesture, bool> register, Func<bool> printScreenTaken, Action openPrintScreenSettings) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GestureText))]
    private HotkeyGesture _gesture = current;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    [ObservableProperty]
    private bool _showSettingsButton;

    public string GestureText => Gesture.ToString();
    public bool HasMessage => Message is not null;
    public HotkeyGesture? Accepted { get; private set; }

    public event Action? CloseRequested;

    public void KeyPressed(HotkeyModifiers modifiers, int virtualKey)
    {
        var typed = new HotkeyGesture(modifiers, virtualKey);
        if (!typed.IsValid) { Report(Texts.HotkeyInvalid); return; }
        Gesture = typed;
        if (IsPlainPrintScreen && printScreenTaken()) Report(Texts.PrintScreenTaken, true);
        else Report(null);
    }

    [RelayCommand]
    private void Save()
    {
        if (IsPlainPrintScreen && printScreenTaken()) { Report(Texts.PrintScreenTaken, true); return; }
        if (!register(Gesture)) { Report(string.Format(Texts.HotkeyInUse, Gesture)); return; }
        Accepted = Gesture;
        CloseRequested?.Invoke();
    }

    [RelayCommand]
    private void OpenSettings() => openPrintScreenSettings();

    private bool IsPlainPrintScreen => Gesture is { IsPrintScreen: true, Modifiers: HotkeyModifiers.None };

    private void Report(string? message, bool settings = false)
    {
        Message = message;
        ShowSettingsButton = settings;
    }
}
