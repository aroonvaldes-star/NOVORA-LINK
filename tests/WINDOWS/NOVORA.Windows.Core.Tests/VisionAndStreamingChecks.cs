using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NOVORA.Model;
using NOVORA.Streaming;
using NOVORA.Tests.Common;
using NOVORA.VisionEngine.Protocol;
using NOVORA.VisionEngine.Video;

namespace NOVORA.Windows.Core.Tests;

internal static class VisionAndStreamingChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("VisionEngine", "Binary protocol reads big-endian headers and validates codecs", () =>
        {
            byte[] buf4 = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(buf4, (uint)VEProtocolCodec.H264);
            Assert.Equal((uint)VEProtocolCodec.H264, VEProtocolBinary.ReadUInt32VE(buf4));

            byte[] buf8 = new byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(buf8, 0x0102030405060708UL);
            Assert.Equal(0x0102030405060708UL, VEProtocolBinary.ReadUInt64VE(buf8));

            Assert.Throws<ArgumentException>(() => VEProtocolBinary.ReadUInt32VE(new byte[3]));
            Assert.Throws<ArgumentException>(() => VEProtocolBinary.ReadUInt64VE(new byte[7]));
        });

        runner.Add("VisionEngine", "Media packet budget enforces hard 32 MiB cap and per-packet 8 MiB cap", () =>
        {
            var budget = new VEMediaPacketBudget();
            Assert.False(budget.TryReserve(0));
            Assert.False(budget.TryReserve(-1));
            Assert.False(budget.TryReserve(VEMediaPacketBudget.MaximumPacketBytes + 1));

            for (int i = 0; i < 4; i++)
                Assert.True(budget.TryReserve(VEMediaPacketBudget.MaximumPacketBytes));

            Assert.False(budget.TryReserve(1), "Total budget must stop at 32 MiB.");
            budget.Release(VEMediaPacketBudget.MaximumPacketBytes);
            Assert.True(budget.TryReserve(1024));
        });

        runner.Add("VisionEngine", "Windows acceleration capability matrix matches GPU vendor + API flags", () =>
        {
            var none = VEAccelerationCapabilities.NoneVE();
            Assert.True(none.SupportsVE(VEAccelerationBackend.Software));
            Assert.False(none.SupportsVE(VEAccelerationBackend.NvidiaNvdec));
            Assert.False(none.SupportsVE(VEAccelerationBackend.Intel));

            var nvidia = new VEAccelerationCapabilities(D3D11VA: true, NVDEC: true, IntelQSV: false, NvidiaGpu: true, IntelGpu: false, AmdGpu: false);
            Assert.True(nvidia.SupportsVE(VEAccelerationBackend.NvidiaNvdec));
            Assert.True(nvidia.SupportsVE(VEAccelerationBackend.D3D11VA));
            Assert.False(nvidia.SupportsVE(VEAccelerationBackend.Intel));
        });

        runner.Add("VisionEngine", "VEAccelerationState reports per-backend Active only after decoded frames and never claims zero-copy", () =>
        {
            VEAccelerationState d3d11Pending = VEAccelerationState.FromDecoder("h264_d3d11va", 0);
            Assert.Equal(VEAccelerationBackend.D3D11VA, d3d11Pending.Backend);
            Assert.True(d3d11Pending.Selected);
            Assert.False(d3d11Pending.Active, "D3D11VA must not report Active before decoding frames.");
            Assert.Contains("CPU", d3d11Pending.Evidence);
            Assert.False(d3d11Pending.Evidence.Contains("zero-copy", StringComparison.OrdinalIgnoreCase));
            Assert.False(d3d11Pending.Evidence.Contains("zero copy", StringComparison.OrdinalIgnoreCase));

            VEAccelerationState d3d11Active = VEAccelerationState.FromDecoder("hevc_d3d11va", 1);
            Assert.Equal(VEAccelerationBackend.D3D11VA, d3d11Active.Backend);
            Assert.True(d3d11Active.Selected);
            Assert.True(d3d11Active.Active);
            Assert.Contains("D3D11VA", d3d11Active.Evidence);
            Assert.Contains("CPU", d3d11Active.Evidence);
            Assert.False(d3d11Active.Evidence.Contains("zero-copy", StringComparison.OrdinalIgnoreCase));
            Assert.False(d3d11Active.Evidence.Contains("zero copy", StringComparison.OrdinalIgnoreCase));

            VEAccelerationState cuvidPending = VEAccelerationState.FromDecoder("h264_cuvid", 0);
            Assert.Equal(VEAccelerationBackend.NvidiaNvdec, cuvidPending.Backend);
            Assert.True(cuvidPending.Selected);
            Assert.False(cuvidPending.Active, "CUVID must not report Active before decoding frames.");
            Assert.Contains("CUVID", cuvidPending.Evidence);
            Assert.False(cuvidPending.Evidence.Contains("zero-copy", StringComparison.OrdinalIgnoreCase));

            VEAccelerationState cuvidActive = VEAccelerationState.FromDecoder("h264_cuvid", 5);
            Assert.Equal(VEAccelerationBackend.NvidiaNvdec, cuvidActive.Backend);
            Assert.True(cuvidActive.Active);
            Assert.Contains("NVIDIA NVDEC", cuvidActive.Evidence);
            Assert.Contains("CPU", cuvidActive.Evidence);
            Assert.False(cuvidActive.Evidence.Contains("zero-copy", StringComparison.OrdinalIgnoreCase));

            VEAccelerationState swPending = VEAccelerationState.FromDecoder("h264", 0);
            Assert.Equal(VEAccelerationBackend.Software, swPending.Backend);
            Assert.True(swPending.Selected);
            Assert.False(swPending.Active, "Software fallback must not report Active before decoding frames.");
            Assert.Contains("FFmpeg Software", swPending.Evidence);

            VEAccelerationState swActive = VEAccelerationState.FromDecoder("h264", 3);
            Assert.Equal(VEAccelerationBackend.Software, swActive.Backend);
            Assert.True(swActive.Active);
            Assert.Contains("FFmpeg Software", swActive.Evidence);

            VEAccelerationState none = VEAccelerationState.FromDecoder("Sin decoder", 10);
            Assert.Equal(VEAccelerationBackend.Software, none.Backend);
            Assert.False(none.Selected);
            Assert.False(none.Active);
        });

        runner.Add("VisionEngine", "D3D11VA pixel-format selector chooses D3D11 when offered, falls back to 8-bit CPU, and rejects 10-bit cleanly", () =>
        {
            // Picks D3D11 even when CPU formats precede it.
            int pickedHw = VEVideoPixelFormatSelector.SelectFormatVE(
                [VEVideoPixelFormatSelector.AvPixFmtYuv420P, VEVideoPixelFormatSelector.AvPixFmtD3D11, VEVideoPixelFormatSelector.AvPixFmtNv12, VEVideoPixelFormatSelector.AvPixFmtNone]);
            Assert.Equal(VEVideoPixelFormatSelector.AvPixFmtD3D11, pickedHw);

            // Falls back to 8-bit NV12 (preferred) or YUV420P when D3D11 is not offered.
            int pickedNv12 = VEVideoPixelFormatSelector.SelectFormatVE(
                [VEVideoPixelFormatSelector.AvPixFmtYuv420P, VEVideoPixelFormatSelector.AvPixFmtNv12, VEVideoPixelFormatSelector.AvPixFmtNone]);
            Assert.Equal(VEVideoPixelFormatSelector.AvPixFmtNv12, pickedNv12);

            int pickedYuv420p = VEVideoPixelFormatSelector.SelectFormatVE(
                [VEVideoPixelFormatSelector.AvPixFmtP010Le, VEVideoPixelFormatSelector.AvPixFmtYuv420P, VEVideoPixelFormatSelector.AvPixFmtNone]);
            Assert.Equal(VEVideoPixelFormatSelector.AvPixFmtYuv420P, pickedYuv420p);

            // Disallowing hardware skips D3D11 and selects 8-bit CPU format.
            int cpuOnly = VEVideoPixelFormatSelector.SelectFormatVE(
                [VEVideoPixelFormatSelector.AvPixFmtD3D11, VEVideoPixelFormatSelector.AvPixFmtNv21, VEVideoPixelFormatSelector.AvPixFmtNone],
                allowHardware: false);
            Assert.Equal(VEVideoPixelFormatSelector.AvPixFmtNv21, cpuOnly);

            // Rejects 10-bit-only lists cleanly with AvPixFmtNone for software fallback.
            int rejected10Bit = VEVideoPixelFormatSelector.SelectFormatVE(
                [VEVideoPixelFormatSelector.AvPixFmtP010Le, VEVideoPixelFormatSelector.AvPixFmtYuv420P10Le, VEVideoPixelFormatSelector.AvPixFmtNone]);
            Assert.Equal(VEVideoPixelFormatSelector.AvPixFmtNone, rejected10Bit);

            // CPU pixel format compatibility check accepts only 8-bit renderer formats and rejects 10-bit & GPU formats.
            Assert.True(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtYuv420P));
            Assert.True(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtNv12));
            Assert.True(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtNv21));
            Assert.False(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtP010Le));
            Assert.False(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtYuv420P10Le));
            Assert.False(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtD3D11));
            Assert.False(VEVideoPixelFormatSelector.IsSupportedCpuPixelFormatVE(VEVideoPixelFormatSelector.AvPixFmtNone));
        });

        runner.Add("Compatibility", "Device compatibility profile evaluates LinkEngine, VisionEngine, and ABI capabilities", () =>
        {
            var modern = new NLModelCompatibilityProfileDevice
            {
                Manufacturer = "Samsung",
                Model = "Galaxy S24",
                AndroidVersion = "14",
                AndroidSdk = 34,
                PrimaryAbi = "arm64-v8a",
                SupportedAbis = ["arm64-v8a", "armeabi-v7a"],
                SupportsH264 = true,
                SupportsH265 = true,
                SupportsOpus = true,
                DisplayDetected = true,
                NativeWidth = 1080,
                NativeHeight = 2340,
                MaxRefreshRateHz = 120,
                LinkEngine = NLModelCompatibilityLevelDevice.Full,
                VisionEngine = NLModelCompatibilityLevelDevice.Full
            };

            Assert.True(modern.IsArm64);
            Assert.True(modern.MeetsLinkEngineAndroidVersion);
            Assert.True(modern.SupportsVpnService);
            Assert.Equal(NLModelCompatibilityLevelDevice.Full, modern.Overall);

            var legacy = modern with
            {
                AndroidSdk = 24,
                LinkEngine = NLModelCompatibilityLevelDevice.Unsupported
            };
            Assert.False(legacy.MeetsLinkEngineAndroidVersion);
            Assert.Equal(NLModelCompatibilityLevelDevice.Unsupported, legacy.Overall);
        });

        runner.Add("Streaming", "Stream settings defaults and monitor labels format metrics safely", () =>
        {
            var settings = new NLStreamSettings();
            Assert.Equal(NLStreamMode.Rtmp, settings.Mode);
            Assert.Equal(NLStreamVideoSource.Desktop, settings.VideoSource);
            Assert.Equal("auto", settings.Encoder);
            Assert.Equal("veryfast", settings.Preset);
            Assert.True(NLStreamSettings.Encoders.Contains("h264_nvenc"));

            var sample = new NLStreamMonitorSample(
                DateTimeOffset.UtcNow,
                NLStreamMode.Rtmp,
                NLStreamMonitorState.Active,
                Fps: 59.9,
                BitrateKbps: 4500,
                Duration: TimeSpan.FromMinutes(12),
                SpeedX: 1.0,
                Congestion: null,
                SkippedFrames: 0,
                Detail: "ok");

            Assert.True(sample.IsActive);
            Assert.Equal("RTMP / ffmpeg", sample.ModeLabel);
            Assert.Equal("59.9", sample.FpsLabel);
            Assert.Equal("4.50 Mbps", sample.BitrateLabel);
            Assert.Equal("00:12:00", sample.DurationLabel);
            Assert.Equal("1.00x", sample.HealthLabel);
        });

        runner.Add("Streaming", "Video source selection builds valid ffmpeg RTMP and MKV arguments and blocks option injection", () =>
        {
            Assert.Equal("VisionEngine (Teléfono)", NLStreamSettings.DescribeVideoSource(NLStreamVideoSource.VisionEngine));
            Assert.Equal("Pantalla completa", NLStreamSettings.DescribeVideoSource(NLStreamVideoSource.Desktop));
            Assert.Equal("Cámara (/dev/video0)", NLStreamSettings.DescribeVideoSource(NLStreamVideoSource.Camera, "/dev/video0"));
            Assert.Equal("Personalizada (rtsp://cam/live)", NLStreamSettings.DescribeVideoSource(NLStreamVideoSource.Custom, "rtsp://cam/live"));

            var discovered = NLStreamingService.DiscoverVideoSources(visionEngineActive: true, visionEngineDetail: "1080x2400");
            Assert.True(discovered.Any(o => o.Kind == NLStreamVideoSource.VisionEngine));
            Assert.True(discovered.Any(o => o.Kind == NLStreamVideoSource.Desktop));

            var veRtmp = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.VisionEngine,
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret-key-123",
                Fps = 60,
                BitrateKbps = 6000
            };
            string veArgs = NLStreamingService.BuildFfmpegArguments(veRtmp);
            Assert.Contains("-f rawvideo", veArgs);
            Assert.Contains("-pixel_format rgba", veArgs);
            Assert.Contains("visionengine://live", veArgs);
            Assert.Contains("-c:v libx264", veArgs);
            Assert.Contains("rtmp://live.example.com/app/***", veArgs);
            Assert.False(veArgs.Contains("secret-key-123", StringComparison.Ordinal));

            var customRtsp = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Custom,
                VideoSourceInput = "rtsp://192.168.1.50:554/stream",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            };
            string customRtspArgs = NLStreamingService.BuildFfmpegArguments(customRtsp);
            Assert.Contains("-i rtsp://192.168.1.50:554/stream", customRtspArgs);
            Assert.False(customRtspArgs.Contains(" -re ", StringComparison.Ordinal));

            var customFile = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Custom,
                VideoSourceInput = "/tmp/sample.mp4"
            };
            string recArgs = NLStreamingService.BuildFfmpegRecordingArguments(customFile, "/tmp/out.mkv");
            Assert.Contains("-n", recArgs);
            Assert.Contains("-re -i /tmp/sample.mp4", recArgs);
            Assert.Contains("-f matroska /tmp/out.mkv", recArgs);

            if (OperatingSystem.IsLinux())
            {
                var cam = new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.Camera,
                    VideoSourceInput = "/dev/video0",
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "secret"
                };
                string camArgs = NLStreamingService.BuildFfmpegArguments(cam);
                Assert.Contains("-f v4l2", camArgs);
                Assert.Contains("-i /dev/video0", camArgs);

                var monitor = new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.Desktop,
                    VideoSourceInput = ":0.0+1920,0|1920x1080",
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "secret"
                };
                string monitorArgs = NLStreamingService.BuildFfmpegArguments(monitor);
                Assert.Contains("-video_size 1920x1080", monitorArgs);
                Assert.Contains("-i \":0.0+1920,0\"", monitorArgs);
            }

            // Validation guards: empty required sources and option injection must fail cleanly.
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.BuildFfmpegArguments(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Window,
                VideoSourceInput = "",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.BuildFfmpegArguments(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Custom,
                VideoSourceInput = "-f lavfi",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }));
        });

        runner.AddAsync("Streaming", "VisionEngine RTMP source fails clearly when no frame provider is active", async () =>
        {
            await using var service = new NLStreamingService();
            var settings = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.VisionEngine,
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            };
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync(settings));
        });

        runner.AddAsync("Streaming", "StartRecordingAsync fails clearly without an active VisionEngine frame provider or valid output path", async () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-rec-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                await using var service = new NLStreamingService();
                var veSettings = new NLStreamSettings { VideoSource = NLStreamVideoSource.VisionEngine };

                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(veSettings, ""));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(veSettings, tempDir));
                Assert.False(service.IsRecording);

                // Provider attached but returning false (no active VE video signal yet)
                service.SetVisionEngineFrameProvider((ref long _, ref byte[]? _, out int w, out int h, out bool isBgra) =>
                {
                    w = 0;
                    h = 0;
                    isBgra = false;
                    return false;
                });
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(veSettings, tempDir));
                Assert.False(service.IsRecording);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Streaming", "ValidateForPersistence canonicalizes aliases and rejects out-of-range settings", () =>
        {
            NLStreamSettings normalized = NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                Mode = NLStreamMode.Rtmp,
                VideoSource = (NLStreamVideoSource)999,
                VideoSourceInput = "  rtsp://cam/live  ",
                RtmpUrl = "",
                RtmpKey = "",
                ObsHost = "   ",
                ObsPort = 4455,
                Encoder = "nvenc",
                Preset = "  FAST ",
                Tune = "unknown-tune",
                PixelFormat = "unknown-pixfmt",
                BitrateKbps = 4500,
                Fps = 60,
                KeyframeSeconds = 2,
                AudioBitrateKbps = 160
            });

            Assert.Equal(NLStreamVideoSource.Desktop, normalized.VideoSource);
            Assert.Equal("rtsp://cam/live", normalized.VideoSourceInput);
            Assert.Equal("127.0.0.1", normalized.ObsHost);
            Assert.Equal("h264_nvenc", normalized.Encoder);
            Assert.Equal("fast", normalized.Preset);
            Assert.Equal("zerolatency", normalized.Tune);
            Assert.Equal("yuv420p", normalized.PixelFormat);

            Assert.Equal("auto", NLStreamingService.ValidateForPersistence(new NLStreamSettings { Encoder = "bogus" }).Encoder);
            Assert.Equal("libx264", NLStreamingService.ValidateForPersistence(new NLStreamSettings { Encoder = "x264" }).Encoder);

            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { BitrateKbps = 50 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { BitrateKbps = 100_001 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { Fps = 0 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { Fps = 121 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { ObsPort = 0 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { ObsPort = 65536 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { KeyframeSeconds = 0 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { AudioBitrateKbps = 16 }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoSourceInput = "-re" }));
        });

        runner.Add("Streaming", "NLStreamSettingsStore falls back out-of-range fields to defaults and rejects corrupt JSON", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-stream-corrupt-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(tempDir, "streaming.json");
            Directory.CreateDirectory(tempDir);
            try
            {
                var store = new NLStreamSettingsStore(path);

                // Missing file returns defaults
                NLStreamSettings missing = store.Load();
                Assert.Equal(4500, missing.BitrateKbps);
                Assert.Equal(30, missing.Fps);

                // JSON null returns defaults
                File.WriteAllText(path, "null");
                NLStreamSettings nullJson = store.Load();
                Assert.Equal(NLStreamMode.Rtmp, nullJson.Mode);
                Assert.Equal(4500, nullJson.BitrateKbps);

                // Out-of-range numeric fields, invalid enums, and blank strings fall back safely to defaults
                File.WriteAllText(path, """
                {
                  "Mode": 999,
                  "VideoSource": 999,
                  "BitrateKbps": 999999,
                  "Fps": -5,
                  "ObsHost": "   ",
                  "ObsPort": 99999,
                  "Encoder": "",
                  "Preset": "  ",
                  "Tune": "",
                  "KeyframeSeconds": 50,
                  "AudioBitrateKbps": 5,
                  "PixelFormat": ""
                }
                """);
                NLStreamSettings clamped = store.Load();
                Assert.Equal(NLStreamMode.Rtmp, clamped.Mode);
                Assert.Equal(NLStreamVideoSource.Desktop, clamped.VideoSource);
                Assert.Equal(4500, clamped.BitrateKbps);
                Assert.Equal(30, clamped.Fps);
                Assert.Equal("127.0.0.1", clamped.ObsHost);
                Assert.Equal(4455, clamped.ObsPort);
                Assert.Equal("auto", clamped.Encoder);
                Assert.Equal("veryfast", clamped.Preset);
                Assert.Equal("zerolatency", clamped.Tune);
                Assert.Equal(2, clamped.KeyframeSeconds);
                Assert.Equal(160, clamped.AudioBitrateKbps);
                Assert.Equal("yuv420p", clamped.PixelFormat);

                // Malformed JSON throws JsonException cleanly
                File.WriteAllText(path, "{not-valid-json");
                Assert.Throws<JsonException>(() => store.Load());
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Streaming", "NLStreamSettingsStore persists LIVE/REC config atomically with encrypted secrets and named profiles", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-stream-store-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(tempDir, "streaming.json");
            try
            {
                var store = new NLStreamSettingsStore(path);
                Assert.False(store.Exists);

                var input = new NLStreamSettings
                {
                    Mode = NLStreamMode.ObsWebSocket,
                    VideoSource = NLStreamVideoSource.Camera,
                    VideoSourceInput = "/dev/video0",
                    VideoSourceLabel = "Integrated Camera (/dev/video0)",
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "super-secret-stream-key",
                    BitrateKbps = 6500,
                    Fps = 60,
                    ObsHost = "192.168.1.25",
                    ObsPort = 4456,
                    ObsPassword = "super-secret-obs-password",
                    ObsScene = "Gaming",
                    Encoder = "h264_nvenc",
                    Preset = "fast",
                    Tune = "film",
                    KeyframeSeconds = 4,
                    AudioEnabled = true,
                    AudioBitrateKbps = 192,
                    AudioDevice = "default",
                    VideoFilter = "scale=1920:1080",
                    PixelFormat = "nv12",
                    LowLatency = false
                };

                store.Save(input);
                Assert.True(store.Exists);

                string rawJson = File.ReadAllText(path);
                Assert.False(rawJson.Contains("super-secret-stream-key", StringComparison.Ordinal));
                Assert.False(rawJson.Contains("super-secret-obs-password", StringComparison.Ordinal));
                Assert.Contains("enc:v1:", rawJson);

                NLStreamSettings loaded = store.Load();
                Assert.Equal(NLStreamMode.ObsWebSocket, loaded.Mode);
                Assert.Equal(NLStreamVideoSource.Camera, loaded.VideoSource);
                Assert.Equal("/dev/video0", loaded.VideoSourceInput);
                Assert.Equal("Integrated Camera (/dev/video0)", loaded.VideoSourceLabel);
                Assert.Equal("rtmp://live.example.com/app", loaded.RtmpUrl);
                Assert.Equal("super-secret-stream-key", loaded.RtmpKey);
                Assert.Equal(6500, loaded.BitrateKbps);
                Assert.Equal(60, loaded.Fps);
                Assert.Equal("192.168.1.25", loaded.ObsHost);
                Assert.Equal(4456, loaded.ObsPort);
                Assert.Equal("super-secret-obs-password", loaded.ObsPassword);
                Assert.Equal("Gaming", loaded.ObsScene);
                Assert.Equal("h264_nvenc", loaded.Encoder);
                Assert.Equal("fast", loaded.Preset);
                Assert.Equal("film", loaded.Tune);
                Assert.Equal(4, loaded.KeyframeSeconds);
                Assert.True(loaded.AudioEnabled);
                Assert.Equal(192, loaded.AudioBitrateKbps);
                Assert.Equal("default", loaded.AudioDevice);
                Assert.Equal("scale=1920:1080", loaded.VideoFilter);
                Assert.Equal("nv12", loaded.PixelFormat);
                Assert.False(loaded.LowLatency);

                // Named stream profiles: SaveProfile, LoadCatalog, and DeleteProfile
                NLStreamSettingsCatalog catAfterSave = store.SaveProfile("Twitch 1080p", input);
                Assert.Equal("Twitch 1080p", catAfterSave.ActiveProfileName);
                Assert.True(catAfterSave.Profiles.Any(p => p.Name == "Twitch 1080p"));
                string rawProfileJson = File.ReadAllText(path);
                Assert.False(rawProfileJson.Contains("super-secret-stream-key", StringComparison.Ordinal));
                Assert.False(rawProfileJson.Contains("super-secret-obs-password", StringComparison.Ordinal));

                NLStreamSettingsCatalog reloadedCatalog = store.LoadCatalog();
                Assert.Equal("Twitch 1080p", reloadedCatalog.ActiveProfileName);
                NLStreamProfile? twitch = reloadedCatalog.Profiles.FirstOrDefault(p => p.Name == "Twitch 1080p");
                Assert.NotNull(twitch);
                Assert.Equal("super-secret-stream-key", twitch!.Settings.RtmpKey);
                Assert.Equal("super-secret-obs-password", twitch.Settings.ObsPassword);
                Assert.Equal(6500, twitch.Settings.BitrateKbps);

                NLStreamSettingsCatalog afterDelete = store.DeleteProfile("Twitch 1080p");
                Assert.False(afterDelete.Profiles.Any(p => p.Name == "Twitch 1080p"));
                Assert.Equal(string.Empty, afterDelete.ActiveProfileName);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.AddAsync("Streaming", "RtmpLoopbackProxy completes full RTMP handshake without deadlock, preserves query, and replaces split placeholder", async () =>
        {
            const string realKey = "live_secret_key_987654321";
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start(1);
            int serverPort = ((IPEndPoint)server.LocalEndpoint).Port;

            using var proxy = new NLStreamingService.RtmpLoopbackProxy(
                $"rtmp://127.0.0.1:{serverPort}/app?auth=ok",
                realKey);

            Assert.False(proxy.LocalFfmpegUrl.Contains(realKey, StringComparison.Ordinal));
            var localUri = new Uri(proxy.LocalFfmpegUrl, UriKind.Absolute);
            Assert.Equal("?auth=ok", localUri.Query);
            string[] segments = localUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, segments.Length);
            Assert.Equal("app", segments[0]);
            string placeholder = segments[1];
            Assert.Equal(Encoding.UTF8.GetByteCount(realKey), Encoding.UTF8.GetByteCount(placeholder));

            byte[] c0c1 = new byte[1537];
            c0c1[0] = 0x03;
            for (int i = 1; i < c0c1.Length; i++) c0c1[i] = (byte)((i * 31) & 0xFF);

            byte[] s0s1s2 = new byte[3073];
            s0s1s2[0] = 0x03;
            for (int i = 1; i < s0s1s2.Length; i++) s0s1s2[i] = (byte)((i * 17) & 0xFF);

            byte[] c2 = new byte[1536];
            for (int i = 0; i < c2.Length; i++) c2[i] = (byte)((i * 13) & 0xFF);

            byte[] amfConnect = [.. Encoding.ASCII.GetBytes("\x03connect\x00app"), 0x00, 0x00, 0x09];
            byte[] amfConnectResult = Encoding.ASCII.GetBytes("_result_connect!");
            string publishPrefix = "\x03publish\x00";
            string publishSuffix = "?auth=ok\x00\x05live";
            string fullPublishWithPlaceholder = publishPrefix + placeholder + publishSuffix;
            string expectedPublishWithRealKey = publishPrefix + realKey + publishSuffix;
            byte[] publishBytes = Encoding.UTF8.GetBytes(fullPublishWithPlaceholder);

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            Task serverTask = Task.Run(async () =>
            {
                using TcpClient upstream = await server.AcceptTcpClientAsync(cts.Token).ConfigureAwait(false);
                upstream.NoDelay = true;
                using NetworkStream stream = upstream.GetStream();

                byte[] rxC0C1 = new byte[1537];
                await stream.ReadExactlyAsync(rxC0C1, cts.Token).ConfigureAwait(false);
                Assert.True(rxC0C1.SequenceEqual(c0c1), "Server must receive intact C0+C1 (1537B) without holdback.");

                await stream.WriteAsync(s0s1s2, cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                byte[] rxC2 = new byte[1536];
                await stream.ReadExactlyAsync(rxC2, cts.Token).ConfigureAwait(false);
                Assert.True(rxC2.SequenceEqual(c2), "Server must receive intact C2 (1536B) without holdback.");

                byte[] rxConnect = new byte[amfConnect.Length];
                await stream.ReadExactlyAsync(rxConnect, cts.Token).ConfigureAwait(false);
                Assert.True(rxConnect.SequenceEqual(amfConnect), "Server must receive connect packet without deadlock.");

                await stream.WriteAsync(amfConnectResult, cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                byte[] rxPublish = new byte[publishBytes.Length];
                await stream.ReadExactlyAsync(rxPublish, cts.Token).ConfigureAwait(false);
                string receivedPublish = Encoding.UTF8.GetString(rxPublish);
                Assert.Equal(expectedPublishWithRealKey, receivedPublish);
                Assert.False(receivedPublish.Contains(placeholder, StringComparison.Ordinal));
            }, cts.Token);

            Task clientTask = Task.Run(async () =>
            {
                using var client = new TcpClient { NoDelay = true };
                await client.ConnectAsync(IPAddress.Loopback, localUri.Port, cts.Token).ConfigureAwait(false);
                using NetworkStream stream = client.GetStream();

                await stream.WriteAsync(c0c1, cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                byte[] rxS0S1S2 = new byte[3073];
                await stream.ReadExactlyAsync(rxS0S1S2, cts.Token).ConfigureAwait(false);
                Assert.True(rxS0S1S2.SequenceEqual(s0s1s2));

                await stream.WriteAsync(c2, cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                await stream.WriteAsync(amfConnect, cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);

                byte[] rxResult = new byte[amfConnectResult.Length];
                await stream.ReadExactlyAsync(rxResult, cts.Token).ConfigureAwait(false);
                Assert.True(rxResult.SequenceEqual(amfConnectResult));

                // Split the placeholder across two separate TCP writes to verify sliding-window replacement.
                int splitAt = publishPrefix.Length + (placeholder.Length / 2);
                await stream.WriteAsync(publishBytes.AsMemory(0, splitAt), cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);
                await Task.Delay(25, cts.Token).ConfigureAwait(false);
                await stream.WriteAsync(publishBytes.AsMemory(splitAt), cts.Token).ConfigureAwait(false);
                await stream.FlushAsync(cts.Token).ConfigureAwait(false);
            }, cts.Token);

            await Task.WhenAll(serverTask, clientTask).ConfigureAwait(false);

            // Dispose must be idempotent.
            proxy.Dispose();
            proxy.Dispose();
        });

        runner.Add("Streaming", "RTMP masking hides multi-segment keys, query params, and userinfo, and rejects rtmpte", () =>
        {
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.BuildFfmpegArguments(new NLStreamSettings
            {
                RtmpUrl = "rtmpte://live.example.com/app",
                RtmpKey = "secret"
            }));
            Assert.Throws<InvalidOperationException>(() => new NLStreamingService.RtmpLoopbackProxy("rtmpte://live.example.com/app", "secret"));

            var complex = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.VisionEngine,
                RtmpUrl = "rtmps://alice:hunter2@live.example.com:443/app?auth=topsecret",
                RtmpKey = "org/channel/stream-secret?token=xyz"
            };
            string masked = NLStreamingService.BuildFfmpegArguments(complex, revealKey: false);
            Assert.Contains("rtmps://***@live.example.com:443/app/***?***", masked);
            Assert.False(masked.Contains("alice", StringComparison.Ordinal));
            Assert.False(masked.Contains("hunter2", StringComparison.Ordinal));
            Assert.False(masked.Contains("topsecret", StringComparison.Ordinal));
            Assert.False(masked.Contains("org/channel", StringComparison.Ordinal));
            Assert.False(masked.Contains("stream-secret", StringComparison.Ordinal));
            Assert.False(masked.Contains("token=xyz", StringComparison.Ordinal));

            string revealed = NLStreamingService.BuildFfmpegArguments(complex, revealKey: true);
            Assert.Contains("rtmps://alice:hunter2@live.example.com:443/app/org/channel/stream-secret?token=xyz&auth=topsecret", revealed);
        });

        runner.Add("Streaming", "ObsHost, videoSize, AudioDevice, and VideoFilter enforce strict validation", () =>
        {
            // ObsHost valid & IPv6 bracketing
            Assert.Equal("127.0.0.1", NLStreamingService.ValidateObsHost("127.0.0.1"));
            Assert.Equal("obs.local", NLStreamingService.ValidateObsHost(" obs.local "));
            Assert.Equal("::1", NLStreamingService.ValidateObsHost("::1"));
            Assert.Equal("::1", NLStreamingService.ValidateObsHost("[::1]"));
            Assert.Equal("ws://[::1]:4455/", NLStreamingService.BuildObsWebSocketUri("::1", 4455).AbsoluteUri);
            Assert.Equal("ws://127.0.0.1:4455/", NLStreamingService.BuildObsWebSocketUri("127.0.0.1", 4455).AbsoluteUri);

            // ObsHost invalid
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateObsHost("127.0.0.1/evil"));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateObsHost("localhost:4455"));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateObsHost("user@localhost"));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateObsHost("bad host"));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { ObsHost = "127.0.0.1/path" }));

            // videoSize validation
            Assert.True(NLStreamingService.IsValidVideoSize("1920x1080"));
            Assert.True(NLStreamingService.IsValidVideoSize("1280x720"));
            Assert.False(NLStreamingService.IsValidVideoSize("0x0"));
            Assert.False(NLStreamingService.IsValidVideoSize("1920x"));
            Assert.False(NLStreamingService.IsValidVideoSize("1920x1080x2"));
            Assert.False(NLStreamingService.IsValidVideoSize("-f lavfi"));
            Assert.False(NLStreamingService.IsValidVideoSize("1920X1080"));
            Assert.False(NLStreamingService.IsValidVideoSize("99999x99999"));

            NLStreamSettings validMonitor = NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0+0,0|1920x1080"
            });
            Assert.Equal(":0.0+0,0|1920x1080", validMonitor.VideoSourceInput);

            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0|-f lavfi"
            }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0|0x0"
            }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0|"
            }));

            // AudioDevice & VideoFilter validation
            NLStreamSettings validAv = NLStreamingService.ValidateForPersistence(new NLStreamSettings
            {
                AudioDevice = "Microphone (USB Audio)",
                VideoFilter = "scale=1920:1080,fps=30"
            });
            Assert.Equal("Microphone (USB Audio)", validAv.AudioDevice);
            Assert.Equal("scale=1920:1080,fps=30", validAv.VideoFilter);

            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { AudioDevice = "-f lavfi" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { AudioDevice = "mic\n-i foo" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoFilter = "-vf evil" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoFilter = "movie=/etc/passwd" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoFilter = "scale=1280:720;movie=a.mp4" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoFilter = "drawtext=textfile=/etc/passwd" }));
            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings { VideoFilter = "scale=1280:720\n-i x" }));
        });

        runner.Add("Streaming", "RecordingDirectory persists in NLStreamSettingsStore without secret leakage and rejects unsafe paths", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-stream-recdir-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(tempDir, "streaming.json");
            try
            {
                var store = new NLStreamSettingsStore(path);
                var settings = new NLStreamSettings
                {
                    Mode = NLStreamMode.Rtmp,
                    VideoSource = NLStreamVideoSource.Desktop,
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "top-secret-rtmp-key",
                    ObsPassword = "top-secret-obs-pass",
                    RecordingDirectory = "/var/tmp/novora-captures",
                    LowLatency = false
                };

                store.Save(settings);
                string json = File.ReadAllText(path);
                Assert.Contains("/var/tmp/novora-captures", json);
                Assert.False(json.Contains("top-secret-rtmp-key", StringComparison.Ordinal));
                Assert.False(json.Contains("top-secret-obs-pass", StringComparison.Ordinal));
                Assert.Contains("enc:v1:", json);

                NLStreamSettings loaded = store.Load();
                Assert.Equal("/var/tmp/novora-captures", loaded.RecordingDirectory);
                Assert.Equal("top-secret-rtmp-key", loaded.RtmpKey);
                Assert.Equal("top-secret-obs-pass", loaded.ObsPassword);
                Assert.False(loaded.LowLatency);

                // Unsafe RecordingDirectory values are rejected on save/validation
                Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings
                {
                    RecordingDirectory = "-f lavfi"
                }));
                Assert.Throws<InvalidOperationException>(() => NLStreamingService.ValidateForPersistence(new NLStreamSettings
                {
                    RecordingDirectory = "/tmp/bad\npath"
                }));

                // Unsafe RecordingDirectory in disk JSON falls back safely to empty string on load
                File.WriteAllText(path, """{ "RecordingDirectory": "-evil-flag" }""");
                NLStreamSettings sanitized = store.Load();
                Assert.Equal("", sanitized.RecordingDirectory);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Streaming", "ParseXrandrActiveMonitors supports positive and negative multi-monitor offsets", () =>
        {
            const string sampleOutput = """
            Monitors: 4
             0: +*DP-1 1920/527x1080/296+0+0  DP-1
             1: +HDMI-1 1920/527x1080/296-1920+0  HDMI-1
             2: +DP-2 2560/597x1440/336+1920-360  DP-2
             3: +DVI-D-1 1280x720-1280-720  DVI-D-1
            """;

            IReadOnlyList<NLStreamVideoSourceOption> monitors = NLStreamingService.ParseXrandrActiveMonitors(sampleOutput, ":0");
            Assert.Equal(4, monitors.Count);
            Assert.Equal(":0.0+0,0|1920x1080", monitors[0].Input);
            Assert.Equal(":0.0+-1920,0|1920x1080", monitors[1].Input);
            Assert.Equal(":0.0+1920,-360|2560x1440", monitors[2].Input);
            Assert.Equal(":0.0+-1280,-720|1280x720", monitors[3].Input);

            // Verify x11grab ffmpeg argument builder normalizes signed offsets cleanly
            string negArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0+-1920,+0|1920x1080",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }, isWindows: false, isMacOs: false);
            Assert.Contains("-f x11grab", negArgs);
            Assert.Contains("-video_size 1920x1080", negArgs);
            Assert.Contains("-i \":0.0+-1920,0\"", negArgs);

            string normPlusArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = ":0.0++1920,+0|1920x1080",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }, isWindows: false, isMacOs: false);
            Assert.Contains("-i \":0.0+1920,0\"", normPlusArgs);
        });

        runner.Add("Streaming", "Windows per-monitor gdigrab generates offset and video_size args and rejects injection", () =>
        {
            string fullArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = "desktop",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-f gdigrab", fullArgs);
            Assert.Contains("-i desktop", fullArgs);
            Assert.False(fullArgs.Contains("-offset_x", StringComparison.Ordinal));

            string monRightArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = "desktop:1920,0,2560,1440",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-f gdigrab", monRightArgs);
            Assert.Contains("-offset_x 1920", monRightArgs);
            Assert.Contains("-offset_y 0", monRightArgs);
            Assert.Contains("-video_size 2560x1440", monRightArgs);
            Assert.Contains("-i desktop", monRightArgs);

            string monLeftArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = "monitor:-1920,-120,1920,1080",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret"
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-offset_x -1920", monLeftArgs);
            Assert.Contains("-offset_y -120", monLeftArgs);
            Assert.Contains("-video_size 1920x1080", monLeftArgs);
            Assert.Contains("-i desktop", monLeftArgs);

            // Option injection and out-of-bounds geometries must be rejected
            string[] badSpecs =
            [
                "desktop:0,0,1920,1080 -f lavfi",
                "monitor:abc,0,1920,1080",
                "desktop:0,0,0,1080",
                "desktop:0,0,99999,1080",
                "desktop:99999,0,1920,1080",
                "desktop -i evil",
                "-offset_x 0"
            ];
            foreach (string bad in badSpecs)
            {
                Assert.Throws<InvalidOperationException>(() => NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.Desktop,
                    VideoSourceInput = bad,
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "secret"
                }, isWindows: true, isMacOs: false));
            }
        });

        runner.Add("Streaming", "ResolveLinuxWindowInput recovers stale X11 window IDs by title and fails clearly when absent", () =>
        {
            var liveWindows = new List<NLStreamVideoSourceOption>
            {
                new(NLStreamVideoSource.Window, "0x06200011", "Mozilla Firefox (0x06200011)", "x11grab · window_id"),
                new(NLStreamVideoSource.Window, "0x07400022", "OBS Studio (0x07400022)", "x11grab · window_id")
            };

            // Direct ID match succeeds
            NLStreamVideoSourceOption? exact = NLStreamingService.ResolveLinuxWindowInput(
                "0x07400022",
                "OBS Studio (0x07400022)",
                liveWindows);
            Assert.NotNull(exact);
            Assert.Equal("0x07400022", exact!.Input);

            // Stale 0x... ID falls back to matching window title
            NLStreamVideoSourceOption? recovered = NLStreamingService.ResolveLinuxWindowInput(
                "0x04000003",
                "Mozilla Firefox (0x04000003)",
                liveWindows);
            Assert.NotNull(recovered);
            Assert.Equal("0x06200011", recovered!.Input);
            Assert.Equal("Mozilla Firefox (0x06200011)", recovered.Label);

            // Runtime resolver updates stale settings transparently
            NLStreamSettings updated = NLStreamingService.ResolveRuntimeVideoSource(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Window,
                VideoSourceInput = "0x04000003",
                VideoSourceLabel = "Mozilla Firefox (0x04000003)"
            }, linuxWindowsOverride: liveWindows, isLinuxOverride: true);
            Assert.Equal("0x06200011", updated.VideoSourceInput);
            Assert.Equal("Mozilla Firefox (0x06200011)", updated.VideoSourceLabel);

            // Unmatched stale window returns null and throws clear message in runtime resolver
            NLStreamVideoSourceOption? missing = NLStreamingService.ResolveLinuxWindowInput(
                "0x04000099",
                "Closed App (0x04000099)",
                liveWindows);
            Assert.True(missing is null);

            Assert.Throws<InvalidOperationException>(() => NLStreamingService.ResolveRuntimeVideoSource(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Window,
                VideoSourceInput = "0x04000099",
                VideoSourceLabel = "Closed App (0x04000099)"
            }, linuxWindowsOverride: liveWindows, isLinuxOverride: true));
        });

        runner.Add("Streaming", "IsWaylandSession detects Wayland even when XWayland DISPLAY is present", () =>
        {
            string? origDisplay = Environment.GetEnvironmentVariable("DISPLAY");
            try
            {
                Environment.SetEnvironmentVariable("DISPLAY", ":0");

                Assert.True(NLStreamingService.IsWaylandSession(waylandDisplay: "wayland-0", xdgSessionType: "x11"));
                Assert.True(NLStreamingService.IsWaylandSession(waylandDisplay: "", xdgSessionType: "wayland"));
                Assert.True(NLStreamingService.IsWaylandSession(waylandDisplay: "", xdgSessionType: "WAYLAND"));
                Assert.False(NLStreamingService.IsWaylandSession(waylandDisplay: "", xdgSessionType: "x11"));
                Assert.False(NLStreamingService.IsWaylandSession(waylandDisplay: "", xdgSessionType: ""));
            }
            finally
            {
                Environment.SetEnvironmentVariable("DISPLAY", origDisplay);
            }
        });

        runner.Add("Streaming", "Wayland Portal monitor and window use frame provider and build valid rawvideo args without PlatformNotSupportedException", () =>
        {
            var portalMonitor = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = NLStreamingService.WaylandPortalMonitorInput,
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret-key",
                Fps = 30
            };
            var portalWindow = new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Window,
                VideoSourceInput = NLStreamingService.WaylandPortalWindowInput,
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret-key",
                Fps = 60
            };

            Assert.True(NLStreamingService.UsesFrameProvider(portalMonitor));
            Assert.True(NLStreamingService.UsesFrameProvider(portalWindow));
            Assert.True(NLStreamingService.UsesFrameProvider(new NLStreamSettings { VideoSource = NLStreamVideoSource.VisionEngine }));
            Assert.True(NLStreamingService.UsesFrameProvider(
                new NLStreamSettings { VideoSource = NLStreamVideoSource.Desktop, VideoSourceInput = "" },
                isLinuxOverride: true,
                isWaylandOverride: true));
            Assert.False(NLStreamingService.UsesFrameProvider(
                new NLStreamSettings { VideoSource = NLStreamVideoSource.Desktop, VideoSourceInput = "" },
                isLinuxOverride: true,
                isWaylandOverride: false));
            Assert.False(NLStreamingService.UsesFrameProvider(
                new NLStreamSettings { VideoSource = NLStreamVideoSource.Camera, VideoSourceInput = "/dev/video0" },
                isLinuxOverride: true,
                isWaylandOverride: true));

            NLStreamSettings persistedMonitor = NLStreamingService.ValidateForPersistence(portalMonitor);
            Assert.Equal(NLStreamingService.WaylandPortalMonitorInput, persistedMonitor.VideoSourceInput);
            NLStreamSettings persistedWindow = NLStreamingService.ValidateForPersistence(portalWindow);
            Assert.Equal(NLStreamingService.WaylandPortalWindowInput, persistedWindow.VideoSourceInput);

            string monitorArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(portalMonitor, isWindows: false, isMacOs: false);
            Assert.Contains("-f rawvideo", monitorArgs);
            Assert.Contains("-pixel_format rgba", monitorArgs);
            Assert.Contains("wayland-portal://live/monitor", monitorArgs);
            Assert.False(monitorArgs.Contains("x11grab", StringComparison.OrdinalIgnoreCase));

            string windowArgs = NLStreamingService.BuildFfmpegArgumentsForPlatform(portalWindow, isWindows: false, isMacOs: false);
            Assert.Contains("-f rawvideo", windowArgs);
            Assert.Contains("-pixel_format rgba", windowArgs);
            Assert.Contains("wayland-portal://live/window", windowArgs);
            Assert.False(windowArgs.Contains("x11grab", StringComparison.OrdinalIgnoreCase));

            string recArgs = NLStreamingService.BuildFfmpegRecordingArguments(portalWindow, "/tmp/wayland-window.mkv");
            Assert.Contains("-f rawvideo", recArgs);
            Assert.Contains("-f matroska /tmp/wayland-window.mkv", recArgs);
        });

        runner.AddAsync("Streaming", "Wayland Portal StartAsync and StartRecordingAsync fail clearly when no frame provider is active", async () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-wayland-rec-" + Guid.NewGuid().ToString("N"));
            try
            {
                await using var service = new NLStreamingService();
                var portalMonitor = new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.Desktop,
                    VideoSourceInput = NLStreamingService.WaylandPortalMonitorInput,
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "secret"
                };
                var portalWindow = new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.Window,
                    VideoSourceInput = NLStreamingService.WaylandPortalWindowInput,
                    RtmpUrl = "rtmp://live.example.com/app",
                    RtmpKey = "secret"
                };

                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync(portalMonitor));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync(portalWindow));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(portalMonitor, tempDir));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(portalWindow, tempDir));
                Assert.False(service.IsLive);
                Assert.False(service.IsRecording);

                // Provider attached but returning no frame yet must also fail cleanly
                service.SetVisionEngineFrameProvider((ref long _, ref byte[]? _, out int w, out int h, out bool updated) =>
                {
                    w = 0;
                    h = 0;
                    updated = false;
                    return false;
                });
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync(portalMonitor));
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartRecordingAsync(portalWindow, tempDir));
                Assert.False(service.IsLive);
                Assert.False(service.IsRecording);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("Streaming", "Windows managed audio builds s16le loopback/VisionEngine args, mixes dual audio, and preserves dshow compatibility", () =>
        {
            string veAutoAudio = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.VisionEngine,
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret",
                AudioEnabled = true,
                AudioDevice = ""
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-f s16le", veAutoAudio);
            Assert.Contains("-ar 48000 -ac 2", veAutoAudio);
            Assert.Contains("-i visionengine://audio", veAutoAudio);
            Assert.Contains("-c:a aac", veAutoAudio);
            Assert.Contains("-af aresample=async=1:first_pts=0", veAutoAudio);

            string desktopWasapiPlusMic = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = "desktop",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret",
                AudioEnabled = true,
                AudioDevice = "",
                MicrophoneEnabled = true,
                MicrophoneDevice = ""
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-i wasapi://loopback/default", desktopWasapiPlusMic);
            Assert.Contains("-i wasapi://capture/default", desktopWasapiPlusMic);
            Assert.Contains("amix=inputs=2", desktopWasapiPlusMic);
            Assert.Contains("-c:a aac", desktopWasapiPlusMic);

            string legacyDshow = NLStreamingService.BuildFfmpegArgumentsForPlatform(new NLStreamSettings
            {
                VideoSource = NLStreamVideoSource.Desktop,
                VideoSourceInput = "desktop",
                RtmpUrl = "rtmp://live.example.com/app",
                RtmpKey = "secret",
                AudioEnabled = true,
                AudioDevice = "Microphone (USB Audio)"
            }, isWindows: true, isMacOs: false);
            Assert.Contains("-f dshow", legacyDshow);
            Assert.Contains("-i \"audio=Microphone (USB Audio)\"", legacyDshow);
        });

        runner.AddAsync("Streaming", "RawAudioLoopbackFeed streams continuous 48 kHz stereo PCM16LE over loopback with silence fill", async () =>
        {
            byte[] tone = new byte[3840];
            for (int i = 0; i < tone.Length; i += 4)
            {
                short sample = (short)(Math.Sin(i * 0.05) * 16000);
                tone[i] = (byte)(sample & 0xFF);
                tone[i + 1] = (byte)((sample >> 8) & 0xFF);
                tone[i + 2] = tone[i];
                tone[i + 3] = tone[i + 1];
            }

            var session = new StubAudioSession(tone);
            using var feed = new NLStreamingService.RawAudioLoopbackFeed(session);
            var uri = new Uri(feed.LocalFfmpegUrl);
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await client.ConnectAsync(IPAddress.Loopback, uri.Port, cts.Token).ConfigureAwait(false);
            using NetworkStream stream = client.GetStream();

            byte[] received = new byte[3840 * 2];
            await stream.ReadExactlyAsync(received, cts.Token).ConfigureAwait(false);

            bool hasNonZero = false;
            for (int i = 0; i < 3840; i++)
            {
                if (received[i] != 0)
                {
                    hasNonZero = true;
                    break;
                }
            }
            Assert.True(hasNonZero, "First PCM chunk must contain real audio samples pushed by the audio session.");

            // Second chunk after session stops pushing must cleanly zero-fill silence instead of stalling.
            bool secondIsSilent = true;
            for (int i = 3840; i < received.Length; i++)
            {
                if (received[i] != 0)
                {
                    secondIsSilent = false;
                    break;
                }
            }
            Assert.True(secondIsSilent, "Idle PCM chunk must emit silence to prevent RTMP/FLV muxer stalls.");
        });

        runner.Add("Streaming", "NLStreamSettingsStore tracks AudioConfigured for legacy Windows audio migration", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-stream-audiocfg-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(tempDir, "streaming.json");
            Directory.CreateDirectory(tempDir);
            try
            {
                File.WriteAllText(path, """{ "AudioEnabled": false, "AudioDevice": "" }""");
                var store = new NLStreamSettingsStore(path);
                NLStreamSettingsCatalog legacy = store.LoadCatalog();
                Assert.False(legacy.AudioConfigured);
                Assert.False(legacy.Active.AudioEnabled);

                store.Save(new NLStreamSettings { AudioEnabled = false });
                NLStreamSettingsCatalog afterExplicitSave = store.LoadCatalog();
                Assert.True(afterExplicitSave.AudioConfigured);
                Assert.False(afterExplicitSave.Active.AudioEnabled);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.AddAsync("Streaming", "End-to-end FFmpeg muxes audible AAC stereo audio alongside VisionEngine rawvideo (single and dual audio)", async () =>
        {
            if (!IsToolAvailable("ffmpeg") || !IsToolAvailable("ffprobe"))
                return;

            string tempDir = Path.Combine(Path.GetTempPath(), "novora-e2e-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                await using var svc = new NLStreamingService();
                var statuses = new List<string>();
                svc.StatusChanged += m => { lock (statuses) statuses.Add(m); };
                byte[] frame = new byte[320 * 240 * 4];
                for (int i = 0; i < frame.Length; i += 4)
                {
                    frame[i] = 40;
                    frame[i + 1] = 110;
                    frame[i + 2] = 210;
                    frame[i + 3] = 255;
                }
                long seqGen = 0;
                svc.SetVisionEngineFrameProvider((ref long seq, ref byte[]? buf, out int w, out int h, out bool updated) =>
                {
                    w = 320;
                    h = 240;
                    buf ??= new byte[frame.Length];
                    Buffer.BlockCopy(frame, 0, buf, 0, frame.Length);
                    seq = Interlocked.Increment(ref seqGen);
                    updated = true;
                    return true;
                });
                svc.SetAudioSessionFactory((_, _, isMic) => new ContinuousToneAudioSession(isMic ? 880.0 : 440.0));

                // 1) Single audio track (VisionEngine/System audio)
                var single = new NLStreamSettings
                {
                    VideoSource = NLStreamVideoSource.VisionEngine,
                    Fps = 25,
                    BitrateKbps = 1000,
                    AudioEnabled = true,
                    AudioDevice = "",
                    MicrophoneEnabled = false
                };
                string mkvSingle = await svc.StartRecordingAsync(single, tempDir).ConfigureAwait(false);
                await Task.Delay(1800).ConfigureAwait(false);
                await svc.StopRecordingAsync().ConfigureAwait(false);

                VerifyRecordedAudioTrack(mkvSingle, "single", statuses);

                // 2) Dual audio tracks (System/Phone + Microphone mixed via amix)
                var dual = single with
                {
                    MicrophoneEnabled = true,
                    MicrophoneDevice = ""
                };
                string mkvDual = await svc.StartRecordingAsync(dual, tempDir).ConfigureAwait(false);
                await Task.Delay(1800).ConfigureAwait(false);
                await svc.StopRecordingAsync().ConfigureAwait(false);

                VerifyRecordedAudioTrack(mkvDual, "dual", statuses);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, recursive: true); } catch { }
                }
            }
        });
    }

    private static bool IsToolAvailable(string tool)
    {
        try
        {
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tool, "-version")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (proc is null) return false;
            return proc.WaitForExit(3000) && proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void VerifyRecordedAudioTrack(string mediaPath, string label, List<string> statuses)
    {
        string log;
        lock (statuses) log = string.Join(" | ", statuses);
        Assert.True(File.Exists(mediaPath), $"[{label}] Recorded file must exist: {mediaPath}. Statuses: {log}");
        Assert.True(new FileInfo(mediaPath).Length > 1024, $"[{label}] Recorded file must not be empty. Statuses: {log}");

        string probe = RunProcessCapture("ffprobe",
            ["-v", "error", "-show_entries", "stream=codec_type,codec_name,sample_rate,channels,start_time", "-of", "default=noprint_wrappers=1", mediaPath]);
        Assert.Contains("codec_type=video", probe);
        Assert.Contains("codec_type=audio", probe);
        Assert.Contains("codec_name=aac", probe);
        Assert.Contains("sample_rate=48000", probe);
        Assert.Contains("channels=2", probe);

        // Verify audio start_time is near 0 (no Unix-epoch wallclock offset mismatch).
        foreach (string line in probe.Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith("start_time=", StringComparison.Ordinal) &&
                double.TryParse(trimmed["start_time=".Length..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double startSec))
            {
                Assert.True(Math.Abs(startSec) < 10.0, $"Stream start_time must stay aligned near 0s, got {startSec}s.");
            }
        }

        string vol = RunProcessCapture("ffmpeg",
            ["-hide_banner", "-i", mediaPath, "-af", "volumedetect", "-f", "null", "-"]);
        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
            vol, @"mean_volume:\s*(?<db>-?\d+(?:\.\d+)?)\s*dB", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        Assert.True(m.Success, "volumedetect must report mean_volume for the encoded audio stream. Output: " + vol);
        double meanDb = double.Parse(m.Groups["db"].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(meanDb > -40.0, $"Encoded audio must be audible (not silence), got mean_volume={meanDb} dB.");
    }

    private static string RunProcessCapture(string fileName, string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string a in args) psi.ArgumentList.Add(a);
        using System.Diagnostics.Process proc = System.Diagnostics.Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start " + fileName);
        Task<string> stdout = proc.StandardOutput.ReadToEndAsync();
        Task<string> stderr = proc.StandardError.ReadToEndAsync();
        proc.WaitForExit(10000);
        return stdout.GetAwaiter().GetResult() + "\n" + stderr.GetAwaiter().GetResult();
    }

    private sealed class StubAudioSession(byte[] initialChunk) : INLStreamAudioSession
    {
        public void Start(NLStreamAudioChunkHandler onPcm16Le) => onPcm16Le(initialChunk);
        public void Dispose() { }
    }

    private sealed class ContinuousToneAudioSession(double freqHz) : INLStreamAudioSession
    {
        private Timer? _timer;
        private long _sampleIndex;

        public void Start(NLStreamAudioChunkHandler onPcm16Le)
        {
            _timer = new Timer(_ =>
            {
                byte[] buf = new byte[3840];
                for (int i = 0; i < 960; i++)
                {
                    double t = (_sampleIndex++) / 48000.0;
                    short s = (short)(Math.Sin(2.0 * Math.PI * freqHz * t) * 14000);
                    int off = i * 4;
                    buf[off] = (byte)(s & 0xFF);
                    buf[off + 1] = (byte)((s >> 8) & 0xFF);
                    buf[off + 2] = buf[off];
                    buf[off + 3] = buf[off + 1];
                }
                onPcm16Le(buf);
            }, null, 0, 20);
        }

        public void Dispose() => _timer?.Dispose();
    }
}
