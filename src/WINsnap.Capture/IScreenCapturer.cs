using WINsnap.Core.Geometry;
using WINsnap.Core.Imaging;

namespace WINsnap.Capture;

public interface IScreenCapturer
{
    Task<FrozenScreen> CaptureAsync(IReadOnlyList<MonitorInfo> monitors);
    void Trim();
}
