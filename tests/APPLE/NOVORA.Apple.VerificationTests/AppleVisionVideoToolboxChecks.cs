using NOVORA.Control;
using NOVORA.Linux.VisionEngine;
using NOVORA.Tests.Common;

namespace NOVORA.Apple.VerificationTests;

internal static class AppleVisionVideoToolboxChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("AppleVision", "Acceleration profile resolves VideoToolbox for Apple Silicon/macOS and software fallback for saving profiles", () =>
        {
            Assert.Equal("videotoolbox", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Apple, "macos"));
            Assert.Equal("videotoolbox", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Apple, "mac"));
            Assert.Equal(string.Empty, NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Nvidia, "macos"));

            Assert.SequenceEqual([NLAccelerationVendor.Apple], NLAccelerationProfile.VendorsFor("macos"));
            Assert.SequenceEqual(["videotoolbox", "software"], NLAccelerationProfile.BackendsFor(NLAccelerationVendor.Apple, "macos"));

            NLAccelerationChoice autoChoice = NLAccelerationProfile.Select("macos", "Apple M3 Pro", "Balanced", NLAccelerationMode.Automatic);
            Assert.True(autoChoice.UsesHardware);
            Assert.Equal("videotoolbox", autoChoice.Backend);
            Assert.Equal("VideoToolbox", autoChoice.BackendLabel);

            NLAccelerationChoice economyChoice = NLAccelerationProfile.Select("macos", "Apple M3 Pro", "MobileEconomy", NLAccelerationMode.Automatic);
            Assert.False(economyChoice.UsesHardware);
            Assert.Equal("software", economyChoice.Backend);

            NLAccelerationCustomProfile? custom = NLAccelerationProfile.CreateCustom("macos", "Apple", "apple");
            Assert.NotNull(custom);
            Assert.Equal("videotoolbox", custom!.Backend);

            if (OperatingSystem.IsMacOS())
            {
                Assert.Equal("mac", LinuxVisionAcceleration.Platform);
                Assert.SequenceEqual(["videotoolbox"], LinuxVisionAcceleration.SupportedBackends);
                Assert.Equal("videotoolbox", LinuxVisionAcceleration.DefaultBackend);
            }
        });

        runner.Add("AppleVision", "FFmpeg decoder builds clean VideoToolbox pipeline without Linux hwdownload filter", () =>
        {
            var session = new VideoSession(1080, 1920, RotationDegrees: 270, MaxPacketLength: 4 * 1024 * 1024);

            IReadOnlyList<string> vtArgs = LinuxFfmpegVideoDecoder.BuildArguments(
                VideoCodec.H264, session, backend: "videotoolbox", lowLatency: true);

            Assert.True(vtArgs.Contains("-hwaccel") && vtArgs.Contains("videotoolbox"),
                "VideoToolbox pipeline must pass -hwaccel videotoolbox.");
            Assert.False(vtArgs.Contains("-hwaccel_output_format"),
                "VideoToolbox must not force Linux hwaccel_output_format.");
            Assert.False(vtArgs.Any(arg => arg.Contains("hwdownload", StringComparison.Ordinal)),
                "VideoToolbox must not insert Linux hwdownload,format=nv12 filter.");
            Assert.True(vtArgs.Any(arg => arg.Contains("transpose=cclock", StringComparison.Ordinal)),
                "270-degree rotation must apply transpose=cclock.");

            IReadOnlyList<string> hevcArgs = LinuxFfmpegVideoDecoder.BuildArguments(
                VideoCodec.H265, session with { RotationDegrees = 180 }, backend: "videotoolbox", lowLatency: false);
            Assert.True(hevcArgs.Contains("hevc"));
            Assert.True(hevcArgs.Any(arg => arg.Contains("hflip,vflip", StringComparison.Ordinal)));
            Assert.False(hevcArgs.Contains("low_delay"));
        });

        runner.Add("AppleVision", "LinuxVisionSettings accepts videotoolbox backend and validates 4 presets + Custom + legacy migration", () =>
        {
            foreach (string preset in new[] { "Automático", "Competitivo", "Equilibrado", "Calidad" })
            {
                LinuxVisionSettings macPreset = LinuxVisionSettings.ForProfile(preset) with
                {
                    HardwareBackend = "videotoolbox",
                    Acceleration = "Automatic"
                };
                macPreset.Validate();
            }

            var custom = LinuxVisionSettings.ForProfile(
                "Personalizado",
                LinuxVisionSettings.Default with { CustomVideoProfile = new LinuxCustomVideoProfile("10M", 1600, 60, true, false) }) with
            {
                HardwareBackend = "videotoolbox",
                Acceleration = "Automatic"
            };
            custom.Validate();
            Assert.Equal("Custom", custom.Profile);
            Assert.Equal("10M", custom.Bitrate);
            Assert.Equal(1600, custom.MaxSize);

            LinuxVisionSettings migratedLegacy = LinuxVisionSettings.ForProfile("MobileExtreme");
            Assert.Equal("Balanced", migratedLegacy.Profile);
        });
    }
}
