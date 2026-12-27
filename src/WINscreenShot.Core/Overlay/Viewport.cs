using WINscreenShot.Core.Geometry;

namespace WINscreenShot.Core.Overlay;

/// <summary>Zoom da tela congelada. Vale para um monitor por vez; os outros ficam em tamanho real.</summary>
public sealed class Viewport
{
    private static readonly double[] Levels = [1, 1.5, 2, 3, 4, 6, 8, 12, 16];

    private int _level;
    private PixelPoint _panFrom, _panOrigin;

    public MonitorInfo? Monitor { get; private set; }
    /// <summary>Pixel da captura no canto superior esquerdo do monitor.</summary>
    public PixelPoint Origin { get; private set; }
    public double Zoom => Levels[_level];
    public bool IsZoomed => _level > 0;

    /// <summary>Monitor cujas conversões para DIP já levam o zoom em conta.</summary>
    /// <param name="scale">Escala de DPI da janela.</param>
    public MonitorInfo For(MonitorInfo monitor, double scale) => IsZoomed && monitor == Monitor
        ? monitor with { Bounds = monitor.Bounds with { X = Origin.X, Y = Origin.Y }, Scale = scale / Zoom }
        : monitor with { Scale = scale };

    /// <summary>Converte um ponto da tela no pixel da captura que aparece ali.</summary>
    public PixelPoint ToImage(PixelPoint p) => !IsZoomed ? p : new(
        Origin.X + (int)Math.Floor((p.X - Monitor!.Bounds.X) / Zoom),
        Origin.Y + (int)Math.Floor((p.Y - Monitor.Bounds.Y) / Zoom));

    /// <summary>Aproxima ou afasta mantendo sob o mouse o mesmo pixel.</summary>
    public void Step(MonitorInfo monitor, PixelPoint screen, int steps)
    {
        if (monitor != Monitor) Reset();
        Monitor = monitor;
        var anchor = ToImage(screen);
        _level = Math.Clamp(_level + steps, 0, Levels.Length - 1);
        MoveTo(new(anchor.X - (int)Math.Floor((screen.X - monitor.Bounds.X) / Zoom), anchor.Y - (int)Math.Floor((screen.Y - monitor.Bounds.Y) / Zoom)));
    }

    public void BeginPan(PixelPoint screen) => (_panFrom, _panOrigin) = (screen, Origin);

    public void PanTo(PixelPoint screen)
    {
        if (IsZoomed)
            MoveTo(new(_panOrigin.X + (int)Math.Round((_panFrom.X - screen.X) / Zoom), _panOrigin.Y + (int)Math.Round((_panFrom.Y - screen.Y) / Zoom)));
    }

    public void Reset() => (_level, Monitor, Origin) = (0, null, default);

    /// <summary>A imagem nunca deixa uma faixa vazia no monitor.</summary>
    private void MoveTo(PixelPoint origin)
    {
        var b = Monitor!.Bounds;
        int w = (int)Math.Ceiling(b.Width / Zoom), h = (int)Math.Ceiling(b.Height / Zoom);
        Origin = new(Math.Clamp(origin.X, b.X, b.Right - w), Math.Clamp(origin.Y, b.Y, b.Bottom - h));
    }
}
