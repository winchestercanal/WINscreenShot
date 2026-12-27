using System.Windows.Interop;

namespace WINscreenShot.App.Shell;

/// <summary>Janela invisível que recebe mensagens da bandeja e dos atalhos.</summary>
public sealed class MessageWindow : IDisposable
{
    private readonly HwndSource _source;

    public MessageWindow()
    {
        // Precisa ser de nível superior: janelas só de mensagem não recebem o aviso TaskbarCreated.
        _source = new HwndSource(new HwndSourceParameters("WINscreenShot.Messages") { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) });
        _source.AddHook(Hook);
    }

    public event Action<int, nint, nint>? Message;
    public nint Handle => _source.Handle;

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        Message?.Invoke(msg, w, l);
        return 0;
    }

    public void Dispose() => _source.Dispose();
}
