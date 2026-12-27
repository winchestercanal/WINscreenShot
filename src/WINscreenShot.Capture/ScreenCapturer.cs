using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WINscreenShot.Core.Diagnostics;
using WINscreenShot.Core.Geometry;
using WINscreenShot.Core.Imaging;
using WinRT;

namespace WINscreenShot.Capture;

/// <summary>Captura com Windows.Graphics.Capture e recorre ao GDI, por monitor, se algo falhar.</summary>
public sealed class ScreenCapturer : IScreenCapturer, IDisposable
{
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromMilliseconds(700);

    private readonly Lock _gate = new();
    /// <summary>Criar o item de captura leva mais de 100 ms; ele vale enquanto o monitor não mudar.</summary>
    private readonly ConcurrentDictionary<(nint Handle, PixelRect Bounds), GraphicsCaptureItem> _items = new();
    private Gpu? _gpu;
    private bool _borderless;
    private HdrToneMapper? _toneMapper;

    /// <summary>Cria os recursos caros antes do primeiro uso.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            if (!GraphicsCaptureSession.IsSupported()) return;
            _borderless = await GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless)
                == Windows.Security.Authorization.AppCapabilityAccess.AppCapabilityAccessStatus.Allowed;
            _gpu = new Gpu();
        }
        catch (Exception e) { Log.Error("Inicialização da captura", e); }
    }

    public async Task<FrozenScreen> CaptureAsync(IReadOnlyList<MonitorInfo> monitors)
    {
        Dictionary<string, float> hdr;
        try { hdr = HdrInfo.GetHdrMonitors(); }
        catch (Exception e) { Log.Error("Leitura do HDR", e); hdr = []; }

        foreach (var stale in _items.Keys.Where(k => !monitors.Any(m => k == (m.Handle, m.Bounds))))
            _items.TryRemove(stale, out _);

        var frames = await Task.WhenAll(monitors.Select(m => Task.Run(() => CaptureMonitorAsync(m, hdr))));
        return new FrozenScreen(frames);
    }

    private async Task<MonitorFrame> CaptureMonitorAsync(MonitorInfo monitor, Dictionary<string, float> hdr)
    {
        var gpu = _gpu;
        if (gpu is not null)
        {
            try
            {
                float? white = hdr.TryGetValue(monitor.DeviceName, out float nits) ? nits : null;
                return new(monitor, await CaptureWithWgcAsync(gpu, monitor, white));
            }
            catch (Exception e)
            {
                Log.Error("Graphics.Capture falhou; usando GDI", e);
                _items.TryRemove((monitor.Handle, monitor.Bounds), out _);
                RenewIfLost(gpu);
            }
        }
        return new(monitor, GdiCapturer.Capture(monitor));
    }

    private async Task<PixelBuffer> CaptureWithWgcAsync(Gpu gpu, MonitorInfo monitor, float? hdrWhite)
    {
        var item = _items.GetOrAdd((monitor.Handle, monitor.Bounds), static key =>
            GraphicsCaptureItem.TryCreateFromDisplayId(new DisplayId((ulong)key.Handle))
            ?? throw new InvalidOperationException("Monitor indisponível para captura."));
        if (item.Size.Width != monitor.Bounds.Width || item.Size.Height != monitor.Bounds.Height)
            throw new InvalidOperationException("Resolução divergente.");

        var format = hdrWhite is null ? DirectXPixelFormat.B8G8R8A8UIntNormalized : DirectXPixelFormat.R16G16B16A16Float;
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(gpu.WinRtDevice, format, 1, item.Size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        if (_borderless) session.IsBorderRequired = false;

        var arrived = new TaskCompletionSource<Direct3D11CaptureFrame>(TaskCreationOptions.RunContinuationsAsynchronously);
        pool.FrameArrived += (p, _) =>
        {
            if (arrived.Task.IsCompleted) return;
            var f = p.TryGetNextFrame();
            if (f is not null && !arrived.TrySetResult(f)) f.Dispose();
        };
        session.StartCapture();
        using var frame = await arrived.Task.WaitAsync(FrameTimeout);
        return gpu.Read(frame.Surface, monitor.Bounds.Width, monitor.Bounds.Height, hdrWhite is { } w ? MapperFor(w) : null);
    }

    private HdrToneMapper MapperFor(float white)
    {
        lock (_gate)
            return _toneMapper is { } t && t.SdrWhiteNits == white ? t : _toneMapper = new HdrToneMapper(white);
    }

    private void RenewIfLost(Gpu failed)
    {
        lock (_gate)
        {
            if (_gpu != failed || !failed.IsLost) return;
            try { _gpu = new Gpu(); }
            catch (Exception e) { Log.Error("Recriação do dispositivo gráfico", e); _gpu = null; }
        }
    }

    /// <summary>Devolve ao sistema a memória que o driver guarda para a próxima captura.</summary>
    public void Trim()
    {
        try { _gpu?.Trim(); }
        catch (Exception e) { Log.Error("Liberação da memória gráfica", e); }
    }

    public void Dispose() => _gpu?.Dispose();

    private sealed class Gpu : IDisposable
    {
        private readonly ID3D11Device _device;
        private readonly ID3D11DeviceContext _context;
        private readonly Lock _contextGate = new();

        public Gpu()
        {
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [], out _device!, out _context!).CheckError();
            // O Windows usa o mesmo contexto em outra thread durante a captura.
            using (var mt = _device.QueryInterface<ID3D11Multithread>()) mt.SetMultithreadProtected(true);
            using var dxgi = _device.QueryInterface<IDXGIDevice>();
            Marshal.ThrowExceptionForHR(NativeMethods.CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out nint abi));
            try { WinRtDevice = MarshalInterface<IDirect3DDevice>.FromAbi(abi); }
            finally { Marshal.Release(abi); }
        }

        public IDirect3DDevice WinRtDevice { get; }
        public bool IsLost => _device.DeviceRemovedReason.Failure;

        public unsafe PixelBuffer Read(IDirect3DSurface surface, int width, int height, HdrToneMapper? mapper)
        {
            var iid = typeof(ID3D11Texture2D).GUID;
            using var texture = new ID3D11Texture2D(surface.As<IDirect3DDxgiInterfaceAccess>().GetInterface(ref iid));
            var description = texture.Description;
            description.Usage = ResourceUsage.Staging;
            description.BindFlags = BindFlags.None;
            description.CPUAccessFlags = CpuAccessFlags.Read;
            description.MiscFlags = ResourceOptionFlags.None;
            using var staging = _device.CreateTexture2D(description);

            var result = new PixelBuffer(width, height);
            lock (_contextGate)
            {
                _context.CopyResource(staging, texture);
                var map = _context.Map(staging, 0, MapMode.Read);
                try
                {
                    nint source = map.DataPointer;
                    int pitch = (int)map.RowPitch;
                    Parallel.For(0, height, y =>
                    {
                        var row = result.Data.AsSpan(y * result.Stride, result.Stride);
                        var line = (byte*)source + (long)y * pitch;
                        if (mapper is null) new ReadOnlySpan<byte>(line, result.Stride).CopyTo(row);
                        else mapper.ConvertRow(new ReadOnlySpan<ushort>(line, width * 4), row);
                    });
                }
                finally { _context.Unmap(staging, 0); }
            }
            return result;
        }

        public void Trim()
        {
            lock (_contextGate)
            {
                _context.ClearState();
                _context.Flush();
                using var dxgi = _device.QueryInterface<IDXGIDevice3>();
                dxgi.Trim();
            }
        }

        public void Dispose()
        {
            WinRtDevice.Dispose();
            _context.Dispose();
            _device.Dispose();
        }
    }

    [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        nint GetInterface(ref Guid iid);
    }
}
