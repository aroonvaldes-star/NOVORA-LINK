namespace NOVORA.VisionEngine.Video;

public enum VEAccelerationBackend
{
    Automatic,
    D3D11VA,
    NvidiaNvdec,
    Amd,
    Intel,
    Software
}

public sealed record VEAccelerationState(
    VEAccelerationBackend Backend,
    bool Available,
    bool Selected,
    bool Active,
    bool? BenefitMeasured,
    string Evidence)
{
    public static VEAccelerationState FromDecoder(string decoderName, long backendFramesDecoded)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(decoderName);

        bool selected = !string.Equals(decoderName, "Sin decoder", StringComparison.Ordinal);
        bool active = selected && backendFramesDecoded > 0;

        VEAccelerationBackend backend = !selected
            ? VEAccelerationBackend.Software
            : IsD3D11VaDecoderName(decoderName)
                ? VEAccelerationBackend.D3D11VA
                : decoderName.EndsWith("_cuvid", StringComparison.OrdinalIgnoreCase)
                    ? VEAccelerationBackend.NvidiaNvdec
                    : decoderName.EndsWith("_amf", StringComparison.OrdinalIgnoreCase)
                        ? VEAccelerationBackend.Amd
                        : decoderName.EndsWith("_qsv", StringComparison.OrdinalIgnoreCase)
                            ? VEAccelerationBackend.Intel
                            : VEAccelerationBackend.Software;

        string evidence = !selected
            ? "Sin decoder abierto."
            : backend switch
            {
                VEAccelerationBackend.D3D11VA => active
                    ? $"D3D11VA activo ({decoderName}); transferencia a CPU (NV12)."
                    : $"D3D11VA seleccionado ({decoderName}); transferencia a CPU pendiente de frames.",
                VEAccelerationBackend.NvidiaNvdec => active
                    ? $"NVIDIA NVDEC (CUVID) activo ({decoderName}); transferencia a CPU."
                    : $"NVIDIA NVDEC (CUVID) seleccionado ({decoderName}); transferencia a CPU pendiente de frames.",
                VEAccelerationBackend.Amd => active
                    ? $"AMD activo ({decoderName}); transferencia a CPU."
                    : $"AMD seleccionado ({decoderName}); pendiente de frames.",
                VEAccelerationBackend.Intel => active
                    ? $"Intel activo ({decoderName}); transferencia a CPU."
                    : $"Intel seleccionado ({decoderName}); pendiente de frames.",
                _ => active
                    ? $"FFmpeg Software activo ({decoderName})."
                    : $"FFmpeg Software seleccionado ({decoderName}); pendiente de frames."
            };

        return new(
            backend,
            Available: selected,
            Selected: selected,
            Active: active,
            BenefitMeasured: null,
            Evidence: evidence);
    }

    public static bool IsD3D11VaDecoderName(string decoderName)
        => decoderName.EndsWith("_d3d11va", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(decoderName, "d3d11va", StringComparison.OrdinalIgnoreCase);

    public static VEAccelerationState Unavailable(VEAccelerationBackend backend, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(backend, false, false, false, null, reason);
    }
}

/// <summary>
/// Pure-C# FFmpeg pixel format selection for D3D11VA get_format callbacks and
/// CPU frame compatibility validation before handing off to VERendererManager.
/// </summary>
public static class VEVideoPixelFormatSelector
{
    public const int AvPixFmtNone = -1;
    public const int AvPixFmtYuv420P = 0;
    public const int AvPixFmtNv12 = 23;
    public const int AvPixFmtNv21 = 24;
    public const int AvPixFmtYuv420P10Le = 62;
    public const int AvPixFmtP010Le = 158;
    public const int AvPixFmtD3D11 = 171;

    /// <summary>
    /// Returns true only for 8-bit CPU-addressable formats supported by VERendererManager
    /// (YUV420P, NV12, NV21). Rejects hardware formats and 10-bit formats (P010LE, YUV420P10LE).
    /// </summary>
    public static bool IsSupportedCpuPixelFormatVE(int pixFmt)
        => pixFmt is AvPixFmtYuv420P or AvPixFmtNv12 or AvPixFmtNv21;

    /// <summary>
    /// Chooses the D3D11VA hardware format when offered and enabled; otherwise falls back
    /// to a supported 8-bit CPU format (preferring NV12, then YUV420P/NV21). Returns
    /// <see cref="AvPixFmtNone"/> when only unsupported formats (e.g. 10-bit) are offered.
    /// </summary>
    public static int SelectFormatVE(
        ReadOnlySpan<int> offeredFormats,
        int preferredHardwareFormat = AvPixFmtD3D11,
        bool allowHardware = true)
    {
        if (allowHardware && preferredHardwareFormat != AvPixFmtNone)
        {
            for (int i = 0; i < offeredFormats.Length; i++)
            {
                int fmt = offeredFormats[i];
                if (fmt == AvPixFmtNone) break;
                if (fmt == preferredHardwareFormat) return fmt;
            }
        }

        int fallback = AvPixFmtNone;
        for (int i = 0; i < offeredFormats.Length; i++)
        {
            int fmt = offeredFormats[i];
            if (fmt == AvPixFmtNone) break;
            if (fmt == AvPixFmtNv12) return fmt;
            if (fallback == AvPixFmtNone && IsSupportedCpuPixelFormatVE(fmt))
                fallback = fmt;
        }

        return fallback;
    }
}
