using WINscreenShot.Core;
using WINscreenShot.Core.Diagnostics;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Shell;

public sealed class TrayIcon : IDisposable
{
    private const int Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    private const int FlagMessage = 1, FlagIcon = 2, FlagTip = 4, FlagInfo = 0x10, FlagShowTip = 0x80;
    private const int Callback = 0x8001, Selected = 0x400, KeySelected = 0x401, BalloonClicked = 0x405;

    private readonly MessageWindow _window;
    private readonly int _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly nint _icon;
    private string _tip = AppInfo.Name;
    private Action? _balloonAction;

    public TrayIcon(MessageWindow window)
    {
        _window = window;
        ExtractIconEx(Environment.ProcessPath!, 0, out nint large, out _icon, 1);
        if (large != 0) DestroyIcon(large);
        window.Message += OnMessage;
        AddIcon();
    }

    public event Action? Activated;
    public event Action? MenuRequested;

    public string Tip
    {
        set
        {
            _tip = value;
            var data = Data(FlagTip | FlagShowTip);
            Shell_NotifyIcon(Modify, ref data);
        }
    }

    public void ShowMessage(string text, bool isError, Action? onClick = null)
    {
        _balloonAction = onClick;
        var data = Data(FlagInfo);
        data.szInfoTitle = AppInfo.Name;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        data.dwInfoFlags = (isError ? 3 : 1) | 0x10; // sem som
        Shell_NotifyIcon(Modify, ref data);
    }

    private void AddIcon()
    {
        var data = Data(FlagMessage | FlagIcon | FlagTip | FlagShowTip);
        if (!Shell_NotifyIcon(Add, ref data)) Log.Info("A bandeja ainda não aceitou o ícone");
        data.uVersion = 4;
        Shell_NotifyIcon(SetVersion, ref data);
    }

    private NOTIFYICONDATA Data(int flags) => new()
    {
        cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NOTIFYICONDATA>(),
        hWnd = _window.Handle,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = Callback,
        hIcon = _icon,
        szTip = _tip,
        szInfo = "",
        szInfoTitle = "",
    };

    private void OnMessage(int msg, nint w, nint l)
    {
        if (msg == _taskbarCreated) AddIcon(); // o Explorer reiniciou
        if (msg != Callback) return;
        switch ((int)(l & 0xFFFF))
        {
            case Selected or KeySelected: Activated?.Invoke(); break;
            case WM_CONTEXTMENU: MenuRequested?.Invoke(); break;
            case BalloonClicked: _balloonAction?.Invoke(); break;
        }
    }

    public void Dispose()
    {
        _window.Message -= OnMessage;
        var data = Data(0);
        Shell_NotifyIcon(Delete, ref data);
        if (_icon != 0) DestroyIcon(_icon);
    }
}
