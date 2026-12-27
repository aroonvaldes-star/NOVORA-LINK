using System.Runtime.InteropServices;
using NOVORA.Linux;
using NOVORA.Linux.VisionEngine;
using NOVORA.Tests.Common;

namespace NOVORA.Apple.VerificationTests;

internal static class AppleNativeSmokeChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("AppleNative", "SDL3 dynamic library loads and enumerates outputs", () =>
        {
            IntPtr sdl = PlatformRuntime.LoadSdl3("AppleNativeSmoke");
            Assert.True(sdl != IntPtr.Zero, "Expected non-zero SDL3 library handle.");

            IReadOnlyList<LinuxOutputDevice> monitors = LinuxSdlDevices.Monitors();
            Assert.True(monitors.Count >= 1);

            IReadOnlyList<LinuxOutputDevice> audio = LinuxSdlDevices.AudioOutputs();
            Assert.True(audio.Count >= 1);
        }, isNative: true);

        runner.Add("AppleNative", "FFmpeg libavutil/libavcodec ABI pair loads cleanly", () =>
        {
            (IntPtr avUtil, IntPtr avCodec) = PlatformRuntime.LoadFfmpegAudioLibraries();
            try
            {
                Assert.True(avUtil != IntPtr.Zero);
                Assert.True(avCodec != IntPtr.Zero);
            }
            finally
            {
                NativeLibrary.Free(avCodec);
                NativeLibrary.Free(avUtil);
            }
        }, isNative: true);
    }
}
