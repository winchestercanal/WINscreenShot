using static WINscreenShot.Capture.NativeMethods;

namespace WINscreenShot.Capture;

/// <summary>Descobre quais monitores estão em HDR e o brilho do branco SDR de cada um.</summary>
internal static class HdrInfo
{
    private const int PathSize = 72, ModeSize = 64;
    private const uint OnlyActivePaths = 2;
    private const int GetSourceName = 1, GetAdvancedColorInfo = 9, GetSdrWhiteLevel = 11, GetAdvancedColorInfo2 = 15;

    /// <returns>Nome do dispositivo e nits do branco SDR, somente para monitores com HDR ativo.</returns>
    public static unsafe Dictionary<string, float> GetHdrMonitors()
    {
        var result = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        if (GetDisplayConfigBufferSizes(OnlyActivePaths, out uint pathCount, out uint modeCount) != 0) return result;
        var paths = new byte[Math.Max(1, pathCount) * PathSize];
        var modes = new byte[Math.Max(1, modeCount) * ModeSize];
        byte* name = stackalloc byte[84];
        byte* white = stackalloc byte[24];
        fixed (byte* p = paths, m = modes)
        {
            if (QueryDisplayConfig(OnlyActivePaths, ref pathCount, p, ref modeCount, m, 0) != 0) return result;
            for (int i = 0; i < pathCount; i++)
            {
                byte* source = p + i * PathSize, target = source + 20;
                if (!IsHdr(target)) continue;

                Header(name, GetSourceName, 84, source);
                if (DisplayConfigGetDeviceInfo(name) != 0) continue;

                Header(white, GetSdrWhiteLevel, 24, target);
                float nits = DisplayConfigGetDeviceInfo(white) == 0 ? *(uint*)(white + 20) / 1000f * 80f : 200f;
                result[new string((char*)(name + 20))] = nits;
            }
        }
        return result;
    }

    private static unsafe bool IsHdr(byte* target)
    {
        byte* info2 = stackalloc byte[36];
        Header(info2, GetAdvancedColorInfo2, 36, target);
        if (DisplayConfigGetDeviceInfo(info2) == 0) return *(int*)(info2 + 32) == 2; // modo de cor ativo: HDR

        // Antes do Windows 11 24H2.
        byte* info = stackalloc byte[32];
        Header(info, GetAdvancedColorInfo, 32, target);
        return DisplayConfigGetDeviceInfo(info) == 0 && (*(uint*)(info + 20) & 2) != 0;
    }

    /// <summary>Os primeiros campos de origem e destino são iguais: LUID do adaptador (8 bytes) e id (4 bytes).</summary>
    private static unsafe void Header(byte* packet, int type, int size, byte* endpoint)
    {
        new Span<byte>(packet, size).Clear();
        *(int*)packet = type;
        *(int*)(packet + 4) = size;
        Buffer.MemoryCopy(endpoint, packet + 8, 12, 12);
    }
}
