using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;

namespace WINscreenShot.Capture;

public interface IScreenCapturer
{
    Task<FrozenScreen> CaptureAsync(IReadOnlyList<MonitorInfo> monitors);
    void Trim();
}
