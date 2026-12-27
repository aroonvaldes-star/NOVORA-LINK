using System.Runtime.InteropServices;
using NOVORA.Linux;
using NOVORA.Linux.VisionEngine;
using NOVORA.Tests.Common;

namespace NOVORA.Linux.VerificationTests;

internal static class LinuxNativeSmokeChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("Native", "SDL3 shared library loads and enumerates outputs under dummy/native driver", () =>
        {
            IntPtr sdl = PlatformRuntime.LoadSdl3("LinuxNativeSmoke");
            Assert.True(sdl != IntPtr.Zero, "Expected non-zero SDL3 library handle.");

            IReadOnlyList<LinuxOutputDevice> monitors = LinuxSdlDevices.Monitors();
            Assert.True(monitors.Count >= 1, "Monitors list must include system default entry.");

            IReadOnlyList<LinuxOutputDevice> audio = LinuxSdlDevices.AudioOutputs();
            Assert.True(audio.Count >= 1, "Audio outputs list must include system default entry.");
        }, isNative: true);

        runner.Add("Native", "FFmpeg libavutil/libavcodec ABI pair loads cleanly on Linux", () =>
        {
            (IntPtr avUtil, IntPtr avCodec) = PlatformRuntime.LoadFfmpegAudioLibraries();
            try
            {
                Assert.True(avUtil != IntPtr.Zero, "Expected valid libavutil handle.");
                Assert.True(avCodec != IntPtr.Zero, "Expected valid libavcodec handle.");
            }
            finally
            {
                NativeLibrary.Free(avCodec);
                NativeLibrary.Free(avUtil);
            }
        }, isNative: true);
    }
}
