using WINscreenShot.Capture;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Tests;

/// <summary>Usam os monitores reais desta máquina. Nenhuma imagem é gravada.</summary>
public class RealScreenTests
{
    [Fact]
    public async Task Graphics_Capture_e_GDI_veem_a_mesma_tela()
    {
        var monitors = MonitorEnumerator.GetMonitors();
        Assert.NotEmpty(monitors);
        using var capturer = new ScreenCapturer();
        await capturer.InitializeAsync();
        var screen = await capturer.CaptureAsync(monitors);
        foreach (var frame in screen.Frames)
        {
            var gdi = GdiCapturer.Capture(frame.Monitor);
            Assert.True(Similarity(frame.Pixels, gdi) > 0.9, $"{frame.Monitor.DeviceName} difere");
        }
    }

    [Fact]
    public void Lista_janelas_com_area() => Assert.All(WindowFinder.GetWindows(), w => Assert.False(w.IsEmpty));

    /// <summary>Tolerante: vídeos e animações mudam entre as duas capturas.</summary>
    private static double Similarity(PixelBuffer a, PixelBuffer b)
    {
        int same = 0, total = 0;
        for (int i = 0; i < a.Data.Length; i += 4 * 97, total++)
            if (Math.Abs(a.Data[i] - b.Data[i]) + Math.Abs(a.Data[i + 1] - b.Data[i + 1]) + Math.Abs(a.Data[i + 2] - b.Data[i + 2]) < 24) same++;
        return (double)same / total;
    }
}
