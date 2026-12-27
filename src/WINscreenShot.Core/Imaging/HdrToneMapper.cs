namespace WINscreenShot.Core.Imaging;

/// <summary>
/// Converte scRGB linear (FP16) em sRGB de 8 bits. O branco SDR do Windows vira 255, então o conteúdo
/// comum sai idêntico ao de um monitor SDR; só realces acima disso são reduzidos, preservando o matiz.
/// </summary>
public sealed class HdrToneMapper
{
    private readonly float _inverseWhite;
    private readonly byte[] _lut = new byte[65536];
    private readonly bool[] _over = new bool[65536];

    /// <param name="sdrWhiteNits">Brilho configurado para conteúdo SDR; scRGB 1,0 equivale a 80 nits.</param>
    public HdrToneMapper(float sdrWhiteNits)
    {
        SdrWhiteNits = sdrWhiteNits;
        _inverseWhite = 80f / Math.Max(80f, sdrWhiteNits);
        for (int i = 0; i < 65536; i++)
        {
            float v = (float)BitConverter.UInt16BitsToHalf((ushort)i) * _inverseWhite;
            if (float.IsNaN(v)) v = 0;
            _lut[i] = Encode(v);
            _over[i] = v > 1f;
        }
    }

    public float SdrWhiteNits { get; }

    /// <param name="rgba">Quatro halfs por pixel, na ordem RGBA.</param>
    public void ConvertRow(ReadOnlySpan<ushort> rgba, Span<byte> bgra)
    {
        for (int i = 0; i + 3 < rgba.Length; i += 4)
        {
            ushort r = rgba[i], g = rgba[i + 1], b = rgba[i + 2];
            if (_over[r] || _over[g] || _over[b])
            {
                float fr = Linear(r), fg = Linear(g), fb = Linear(b);
                float k = 1f / Math.Max(fr, Math.Max(fg, fb));
                bgra[i] = Encode(fb * k); bgra[i + 1] = Encode(fg * k); bgra[i + 2] = Encode(fr * k);
            }
            else
            {
                bgra[i] = _lut[b]; bgra[i + 1] = _lut[g]; bgra[i + 2] = _lut[r];
            }
            bgra[i + 3] = 255;
        }
    }

    private float Linear(ushort half)
    {
        float v = (float)BitConverter.UInt16BitsToHalf(half) * _inverseWhite;
        return float.IsNaN(v) ? 0 : Math.Clamp(v, 0, 10000);
    }

    private static byte Encode(float v)
    {
        v = Math.Clamp(v, 0, 1);
        float s = v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1 / 2.4f) - 0.055f;
        return (byte)(s * 255f + 0.5f);
    }
}
