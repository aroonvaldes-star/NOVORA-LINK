using NOVORA.ViewModel;
using NOVORA.VisionEngine.Performance;

namespace NOVORA.Service;

public static class NLServiceVideoProfile
{
    public static VEPerformanceOptions ApplyVE(NLViewModelMain view, VEProfile profile)
    {
        ArgumentNullException.ThrowIfNull(view);
        VEProfileOptions unified = VEProfileOptions.CreateVE(profile);
        view.VisionProfile = profile.ToString();
        var options = VEPerformanceOptions.CreateVE(unified.PerformanceProfile);
        if (profile != VEProfile.Custom)
            ApplyOptionsVE(view, options);
        return options;
    }

    public static VEPerformanceOptions ApplyVE(NLViewModelMain view, VEPerformanceProfile profile)
    {
        ArgumentNullException.ThrowIfNull(view);
        var options = VEPerformanceOptions.CreateVE(profile);
        ApplyOptionsVE(view, options);
        return options;
    }

    private static void ApplyOptionsVE(NLViewModelMain view, VEPerformanceOptions options)
    {
        view.Bitrate = (options.RecommendedBitrate / 1_000_000).ToString(System.Globalization.CultureInfo.InvariantCulture) + "M";
        view.MaxSize = options.MaxSize;
        view.TargetFps = (int)options.MaxFps;
    }
}
