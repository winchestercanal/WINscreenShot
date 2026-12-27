using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using static WINscreenShot.App.NativeMethods;

namespace WINscreenShot.App.Services;

public sealed class ClipboardService(nint owner)
{
    private static readonly uint PngFormat = RegisterClipboardFormat("PNG");

    /// <summary>Publica a imagem como DIB, aceito por todos os apps, e como PNG.</summary>
    public Task SetImageAsync(byte[] dib, byte[] png) => PublishAsync((CF_DIB, dib), (PngFormat, png));

    public Task SetTextAsync(string text) => PublishAsync((CF_UNICODETEXT, Encoding.Unicode.GetBytes(text + '\0')));

    private async Task PublishAsync(params (uint Format, byte[] Data)[] items)
    {
        await OpenAsync();
        try
        {
            if (!EmptyClipboard()) throw new Win32Exception();
            foreach (var (format, data) in items) Put(format, data);
        }
        finally { CloseClipboard(); }
    }

    private async Task OpenAsync()
    {
        for (int attempt = 0; ; attempt++)
        {
            if (OpenClipboard(owner)) return;
            if (attempt == 10) throw new Win32Exception();
            await Task.Delay(30); // outro programa está usando a área de transferência
        }
    }

    private static void Put(uint format, byte[] data)
    {
        nint memory = GlobalAlloc(GMEM_MOVEABLE, (nuint)data.Length);
        if (memory == 0) throw new Win32Exception();
        nint target = GlobalLock(memory);
        Marshal.Copy(data, 0, target, data.Length);
        GlobalUnlock(memory);
        if (SetClipboardData(format, memory) != 0) return; // agora pertence ao Windows
        int error = Marshal.GetLastPInvokeError();
        GlobalFree(memory);
        throw new Win32Exception(error);
    }
}
