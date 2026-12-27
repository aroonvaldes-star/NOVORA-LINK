using NOVORA.VisionEngine.Video;
using NOVORA.NVIDIA;

namespace NOVORA.VisionEngine.Performance;

public sealed record VEProfileOptions(
    VEProfile Profile,
    VEPerformanceProfile PerformanceProfile,
    VEAccelerationRequest AccelerationRequest)
{
    public static VEProfileOptions CreateVE(VEProfile profile) => profile switch
    {
        VEProfile.Automatic => new(profile, VEPerformanceProfile.Balanced, new(VEAccelerationBackend.Automatic)),
        VEProfile.Competitive => new(profile, VEPerformanceProfile.Gaming, new(VEAccelerationBackend.Automatic)),
        VEProfile.Balanced => new(profile, VEPerformanceProfile.Balanced, new(VEAccelerationBackend.Automatic)),
        VEProfile.Quality => new(profile, VEPerformanceProfile.Video, new(VEAccelerationBackend.Automatic)),
        VEProfile.Custom => new(profile, VEPerformanceProfile.Balanced, new(VEAccelerationBackend.Automatic)),
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    public static VEProfile FromLegacyNvidiaVE(string? profile) => profile?.Trim() switch
    {
        "Competitive" => VEProfile.Competitive,
        "Balanced" or "Smooth" or "Disabled" or "Software" => VEProfile.Balanced,
        "VisionPlus" or "Quality" => VEProfile.Quality,
        "Custom" => VEProfile.Custom,
        _ => VEProfile.Automatic
    };

    public NLNVIDIAProfile ToLegacyNvidiaVE() => Profile switch
    {
        VEProfile.Automatic => NLNVIDIAProfile.Automatic,
        VEProfile.Competitive => NLNVIDIAProfile.Competitive,
        VEProfile.Balanced => NLNVIDIAProfile.Balanced,
        VEProfile.Quality => NLNVIDIAProfile.VisionPlus,
        VEProfile.Custom => NLNVIDIAProfile.Balanced,
        _ => throw new ArgumentOutOfRangeException(nameof(Profile))
    };
}
