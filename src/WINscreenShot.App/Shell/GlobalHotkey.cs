using WINscreenShot.Core.Settings;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Shell;

public sealed class GlobalHotkey : IDisposable
{
    private const uint NoRepeat = 0x4000;
    private readonly MessageWindow _window;
    private readonly int _id;
    private bool _registered;

    public GlobalHotkey(MessageWindow window, int id)
    {
        _window = window;
        _id = id;
        window.Message += OnMessage;
    }

    public event Action? Pressed;

    /// <returns>false se outro programa já usa a combinação.</returns>
    public bool Register(HotkeyGesture gesture)
    {
        Unregister();
        return _registered = RegisterHotKey(_window.Handle, _id, (uint)gesture.Modifiers | NoRepeat, (uint)gesture.VirtualKey);
    }

    public void Unregister()
    {
        if (_registered) UnregisterHotKey(_window.Handle, _id);
        _registered = false;
    }

    private void OnMessage(int msg, nint w, nint l)
    {
        if (msg == WM_HOTKEY && w == _id) Pressed?.Invoke();
    }

    public void Dispose()
    {
        Unregister();
        _window.Message -= OnMessage;
    }
}
