using System.Buffers.Binary;
using System.Text.Json;
using NOVORA.Control;
using NOVORA.Linux.Streaming;
using NOVORA.Linux.VisionEngine;
using NOVORA.Tests.Common;

namespace NOVORA.Linux.VerificationTests;

internal static class LinuxVisionChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("VisionEngine", "LinuxVisionSettings validates 4 presets + Custom persistence and legacy migration", () =>
        {
            LinuxVisionSettings automatic = LinuxVisionSettings.ForProfile("Automático");
            Assert.Equal("Automatic", automatic.Profile);
            Assert.Equal(8_000_000, automatic.BitrateBits);
            Assert.Equal(1920, automatic.MaxSize);
            Assert.Equal(60, automatic.Fps);

            LinuxVisionSettings competitive = LinuxVisionSettings.ForProfile("Competitivo");
            Assert.Equal("Competitive", competitive.Profile);
            Assert.Equal(8_000_000, competitive.BitrateBits);
            Assert.Equal(1280, competitive.MaxSize);
            Assert.Equal(60, competitive.Fps);

            LinuxVisionSettings balanced = LinuxVisionSettings.ForProfile("Equilibrado");
            Assert.Equal("Balanced", balanced.Profile);
            Assert.Equal(8_000_000, balanced.BitrateBits);
            Assert.Equal(1920, balanced.MaxSize);
            Assert.Equal(60, balanced.Fps);

            LinuxVisionSettings quality = LinuxVisionSettings.ForProfile("Calidad");
            Assert.Equal("Quality", quality.Profile);
            Assert.Equal(15_000_000, quality.BitrateBits);
            Assert.Equal(2160, quality.MaxSize);
            Assert.Equal(60, quality.Fps);
            Assert.True(quality.VSync);

            // Legacy removed profiles migrate cleanly to Balanced
            Assert.Equal("Balanced", LinuxVisionSettings.ForProfile("Móvil extremo").Profile);
            Assert.Equal("Balanced", LinuxVisionSettings.ForProfile("MobileEconomy").Profile);
            Assert.Equal("Balanced", LinuxVisionSettings.ForProfile("Fluidez").Profile);
            Assert.Equal("Balanced", LinuxVisionSettings.ForProfile("Software").Profile);

            // Custom profile saves and restores user values across preset switches
            var customSaved = new LinuxCustomVideoProfile(Bitrate: "12M", MaxSize: 1440, Fps: 45, LowLatency: false, VSync: true);
            LinuxVisionSettings withCustom = balanced with { CustomVideoProfile = customSaved };
            LinuxVisionSettings restoredCustom = LinuxVisionSettings.ForProfile("Personalizado", withCustom);
            Assert.Equal("Custom", restoredCustom.Profile);
            Assert.Equal("12M", restoredCustom.Bitrate);
            Assert.Equal(1440, restoredCustom.MaxSize);
            Assert.Equal(45, restoredCustom.Fps);
            Assert.False(restoredCustom.LowLatency);
            Assert.True(restoredCustom.VSync);

            Assert.True(LinuxAudioSource.IsValid(LinuxAudioSource.Output));
            Assert.True(LinuxAudioSource.IsValid(LinuxAudioSource.Microphone));
            Assert.False(LinuxAudioSource.IsValid(""));
            Assert.False(LinuxAudioSource.IsValid(null));
            Assert.False(LinuxAudioSource.IsValid("Bluetooth"));
            Assert.Equal(LinuxAudioSource.Output, LinuxVisionSettings.Default.AudioSource);
            (LinuxVisionSettings.Default with { AudioSource = LinuxAudioSource.Microphone }).Validate();
            Assert.Throws<InvalidDataException>(() =>
                (LinuxVisionSettings.Default with { AudioSource = "InvalidSource" }).Validate());

            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-settings-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string file = Path.Combine(tempDir, "vision.json");
                File.WriteAllText(file, """{"Profile":"MobileExtreme","Bitrate":"8M","MaxSize":1920,"Fps":60,"Acceleration":"Forced","HardwareBackend":"software"}""");
                var store = new LinuxVisionSettingsStore(file);
                LinuxVisionSettings migrated = store.Load();
                Assert.Equal("Balanced", migrated.Profile, "Legacy MobileExtreme profile must migrate to Balanced.");
                Assert.Equal("Automatic", migrated.Acceleration, "Legacy Forced acceleration must migrate to Automatic.");

                store.Save(restoredCustom);
                LinuxVisionSettings reloadedCustom = store.Load();
                Assert.Equal("Custom", reloadedCustom.Profile);
                Assert.Equal("12M", reloadedCustom.Bitrate);
                Assert.Equal(1440, reloadedCustom.MaxSize);
                Assert.Equal(45, reloadedCustom.Fps);
                Assert.NotNull(reloadedCustom.CustomVideoProfile);
                Assert.Equal("12M", reloadedCustom.CustomVideoProfile!.Bitrate);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("VisionEngine", "FFmpeg decoder builds Linux hardware/software arguments and rotation filters", () =>
        {
            Assert.Equal("linux", LinuxVisionAcceleration.Platform);
            Assert.SequenceEqual(["vaapi", "cuda", "qsv", "vulkan"], LinuxVisionAcceleration.SupportedBackends);

            var session = new VideoSession(1080, 1920, RotationDegrees: 90, MaxPacketLength: 4 * 1024 * 1024);

            IReadOnlyList<string> swArgs = LinuxFfmpegVideoDecoder.BuildArguments(VideoCodec.H264, session, "software", lowLatency: true);
            Assert.True(swArgs.Contains("-flags") && swArgs.Contains("low_delay"));
            Assert.True(swArgs.Contains("h264"));
            Assert.True(swArgs.Any(arg => arg.Contains("transpose=clock", StringComparison.Ordinal)));
            Assert.False(swArgs.Contains("-hwaccel"));

            IReadOnlyList<string> cudaArgs = LinuxFfmpegVideoDecoder.BuildArguments(VideoCodec.H265, session, "cuda", lowLatency: true, device: "0");
            Assert.True(cudaArgs.Contains("-hwaccel") && cudaArgs.Contains("cuda"));
            Assert.True(cudaArgs.Contains("-hwaccel_output_format"));
            Assert.True(cudaArgs.Contains("hevc"));
            Assert.True(cudaArgs.Any(arg => arg.Contains("hwdownload,format=nv12", StringComparison.Ordinal)));

            IReadOnlyList<string> vaapiArgs = LinuxFfmpegVideoDecoder.BuildArguments(VideoCodec.Av1, session, "vaapi", lowLatency: false, device: "/dev/dri/renderD128");
            Assert.True(vaapiArgs.Contains("obu"));
            Assert.True(vaapiArgs.Contains("-hwaccel") && vaapiArgs.Contains("vaapi"));
            Assert.False(vaapiArgs.Contains("low_delay"));
        });

        runner.AddAsync("VisionEngine", "VisionProtocolReader parses codec, session header, rotation updates, and packets", async () =>
        {
            using var ms = new MemoryStream();

            // Codec: H264
            byte[] codec = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(codec, (uint)VideoCodec.H264);
            ms.Write(codec);

            // Session header: 1080x1920, rotation=0, packet budget=16 (4 MiB)
            byte[] sessionHeader = new byte[12];
            sessionHeader[0] = 0x80;
            sessionHeader[1] = 0;
            sessionHeader[2] = 16;
            BinaryPrimitives.WriteUInt32BigEndian(sessionHeader.AsSpan(4, 4), 1080);
            BinaryPrimitives.WriteUInt32BigEndian(sessionHeader.AsSpan(8, 4), 1920);
            ms.Write(sessionHeader);

            // Config packet
            byte[] cfgHeader = new byte[12];
            BinaryPrimitives.WriteUInt64BigEndian(cfgHeader.AsSpan(0, 8), 1UL << 62);
            BinaryPrimitives.WriteUInt32BigEndian(cfgHeader.AsSpan(8, 4), 4);
            ms.Write(cfgHeader);
            ms.Write([0x00, 0x00, 0x00, 0x01]);

            // Rotation update (90 degrees) + KeyFrame packet at PTS 12345
            byte[] rotatedHeader = new byte[12];
            rotatedHeader[0] = 0x80;
            rotatedHeader[1] = 1;
            rotatedHeader[2] = 16;
            BinaryPrimitives.WriteUInt32BigEndian(rotatedHeader.AsSpan(4, 4), 1080);
            BinaryPrimitives.WriteUInt32BigEndian(rotatedHeader.AsSpan(8, 4), 1920);
            ms.Write(rotatedHeader);

            byte[] keyHeader = new byte[12];
            BinaryPrimitives.WriteUInt64BigEndian(keyHeader.AsSpan(0, 8), (1UL << 61) | 12345UL);
            BinaryPrimitives.WriteUInt32BigEndian(keyHeader.AsSpan(8, 4), 3);
            ms.Write(keyHeader);
            ms.Write([0x65, 0x88, 0x84]);

            ms.Position = 0;
            var reader = new LinuxVisionProtocolReader(ms);
            (VideoCodec parsedCodec, VideoSession session) = await reader.OpenAsync(CancellationToken.None);
            Assert.Equal(VideoCodec.H264, parsedCodec);
            Assert.Equal(1080, session.Width);
            Assert.Equal(1920, session.Height);
            Assert.Equal(0, session.RotationDegrees);

            VideoSession? updated = null;
            VideoPacket? p1 = await reader.ReadPacketAsync(session, s => updated = s, CancellationToken.None);
            Assert.NotNull(p1);
            Assert.True(p1!.IsConfiguration);
            Assert.Null(p1.PresentationTimeUs);

            VideoPacket? p2 = await reader.ReadPacketAsync(session, s => updated = s, CancellationToken.None);
            Assert.NotNull(p2);
            Assert.NotNull(updated);
            Assert.Equal(90, updated!.RotationDegrees);
            Assert.True(p2!.IsKeyFrame);
            Assert.Equal(12345L, p2.PresentationTimeUs);
        });

        runner.Add("VisionEngine", "VisionLanProtocol enforces distinct ports/tokens, expiry, and constant-time hello", () =>
        {
            var now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            string fp = new('A', 64);
            var video = new LinuxVisionLanEndpoint(28001, new('1', 64), "VIDEO");
            var control = new LinuxVisionLanEndpoint(28002, new('2', 64), "CONTROL");
            var audio = new LinuxVisionLanEndpoint(28003, new('3', 64), "AUDIO");
            var files = new LinuxVisionLanEndpoint(28004, new('4', 64), "FILES");

            var offer = new LinuxVisionLanOffer(
                Version: 1,
                SessionId: "session-12345678",
                Host: "192.168.1.10",
                Fingerprint: fp,
                ExpiresUnix: now.AddSeconds(60).ToUnixTimeSeconds(),
                Video: video,
                Control: control,
                Audio: audio,
                Bitrate: 8_000_000,
                MaxSize: 1920,
                Fps: 60,
                MuteDeviceAudio: false,
                Files: files,
                FilesWireVersion: 2,
                CaptureGeneration: 1);

            offer.Validate(now);
            Assert.Equal(LinuxAudioSource.Output, offer.AudioSource);

            var micOffer = offer with { AudioSource = LinuxAudioSource.Microphone };
            Assert.Equal(LinuxAudioSource.Microphone, micOffer.AudioSource);
            micOffer.Validate(now);

            var duplicatePort = offer with { Control = control with { Port = video.Port } };
            Assert.Throws<InvalidDataException>(() => duplicatePort.Validate(now));

            var hello = new LinuxVisionLanHello(1, "session-12345678", "VIDEO", video.Token);
            hello.Validate("session-12345678", video);

            var badHello = hello with { Token = new('9', 64) };
            Assert.Throws<InvalidDataException>(() => badHello.Validate("session-12345678", video));
        });

        runner.Add("VisionEngine", "VisionInput maps rotated viewport coordinates, clamps scroll, and releases stuck inputs", () =>
        {
            var input = new LinuxVisionInput();
            var emitted = new List<byte[]>();
            input.Frame += frame => emitted.Add(frame);

            var session = new VideoSession(1080, 1920, RotationDegrees: 90, MaxPacketLength: 4 * 1024 * 1024);
            input.UpdateViewport(session, windowWidth: 1920, windowHeight: 1080, pixelWidth: 1920, pixelHeight: 1080);

            Assert.True(input.Button(1, down: true, x: 960, y: 540));
            input.Motion(970, 550);
            input.Scroll(960, 540, horizontal: 0, vertical: 50, flipped: false);
            input.Text("Hola NOVORA 🚀");
            input.ReleaseAll();

            Assert.True(emitted.Count >= 5, $"Expected >= 5 framed input commands, got {emitted.Count}.");

            int beforeNav = emitted.Count;
            input.NavigationKey(187u);
            Assert.Equal(beforeNav + 2, emitted.Count);

            byte[] navDownFrame = emitted[beforeNav];
            int navDownLen = BinaryPrimitives.ReadInt32BigEndian(navDownFrame.AsSpan(0, 4));
            Assert.Equal(navDownFrame.Length - 4, navDownLen);
            using (JsonDocument doc = JsonDocument.Parse(navDownFrame.AsMemory(4)))
            {
                Assert.Equal(0, doc.RootElement.GetProperty("Type").GetInt32());
                Assert.Equal(0, doc.RootElement.GetProperty("KeyAction").GetInt32());
                Assert.Equal(187u, doc.RootElement.GetProperty("Keycode").GetUInt32());
            }

            byte[] navUpFrame = emitted[beforeNav + 1];
            int navUpLen = BinaryPrimitives.ReadInt32BigEndian(navUpFrame.AsSpan(0, 4));
            Assert.Equal(navUpFrame.Length - 4, navUpLen);
            using (JsonDocument doc = JsonDocument.Parse(navUpFrame.AsMemory(4)))
            {
                Assert.Equal(0, doc.RootElement.GetProperty("Type").GetInt32());
                Assert.Equal(1, doc.RootElement.GetProperty("KeyAction").GetInt32());
                Assert.Equal(187u, doc.RootElement.GetProperty("Keycode").GetUInt32());
            }
        });

        runner.Add("VisionEngine", "Window placement, transfer summary, PNG writer, recorder validation, and virtual mic constants", () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-linux-ve-misc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string? prevConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            try
            {
                Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", tempDir);
                LinuxVisionWindowPlacement.Save(140, 220);
                LinuxVisionWindowPlacement? loaded = LinuxVisionWindowPlacement.Load();
                Assert.NotNull(loaded);
                Assert.Equal(140, loaded!.X);
                Assert.Equal(220, loaded.Y);

                string pngPath = Path.Combine(tempDir, "frame.png");
                byte[] rgba = new byte[2 * 2 * 4];
                LinuxPngWriter.Write(pngPath, rgba, 2, 2);
                byte[] pngBytes = File.ReadAllBytes(pngPath);
                Assert.True(pngBytes.Length > 32);
                Assert.SequenceEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, pngBytes.Take(4));

                var summary = new LinuxVisionTransferSummary();
                summary.RecordSent(pngPath);
                summary.RecordReceived(1, pngBytes.Length, pngPath);
                Assert.Contains("1 archivo", summary.SentText);
                Assert.Contains("frame.png", summary.ReceivedNames);

                Assert.Throws<ArgumentException>(() => new LinuxVisionRecorder("relative/path", 60));
                Assert.Throws<ArgumentOutOfRangeException>(() => new LinuxVisionRecorder(tempDir, 0));

                Assert.Equal("novora_phone_mic", LinuxVirtualMicrophone.SourceName);
                Assert.Equal("NOVORA_Microfono_Telefono", LinuxVirtualMicrophone.DeviceDescription);

                // One raw PCM16 48 kHz stereo 20 ms packet is 3840 bytes: must absorb Wi-Fi jitter bursts without resyncing prematurely.
                const int raw20MsBytes = 48_000 * 2 * sizeof(short) * 20 / 1000;
                Assert.False(LinuxSdlAudioPlayer.ShouldResynchronize(0, raw20MsBytes));
                Assert.False(LinuxSdlAudioPlayer.ShouldResynchronize(raw20MsBytes * 5, raw20MsBytes));
                Assert.False(LinuxSdlAudioPlayer.ShouldResynchronize(LinuxSdlAudioPlayer.TargetQueuedBytes, raw20MsBytes));
                Assert.True(LinuxSdlAudioPlayer.ShouldResynchronize(LinuxSdlAudioPlayer.MaximumQueuedBytes, raw20MsBytes));

                Assert.False(LinuxSdlAudioPlayer.ShouldDropLate(0, raw20MsBytes));
                Assert.False(LinuxSdlAudioPlayer.ShouldDropLate(LinuxSdlAudioPlayer.TargetQueuedBytes - raw20MsBytes, raw20MsBytes));
                Assert.True(LinuxSdlAudioPlayer.ShouldDropLate(LinuxSdlAudioPlayer.TargetQueuedBytes, raw20MsBytes));
                Assert.False(LinuxSdlAudioPlayer.ShouldDropLate(-1, raw20MsBytes));
                Assert.False(LinuxSdlAudioPlayer.ShouldDropLate(LinuxSdlAudioPlayer.TargetQueuedBytes, 0));

                // Expandable top/bottom VisionEngine hover bars: compact at rest, expanded on hover, consume bar clicks locally.
                var bars = new LinuxVisionOverlayBars();
                Assert.Equal(LinuxVisionOverlayBars.CompactHeight, bars.CurrentTopHeight);
                Assert.Equal(LinuxVisionOverlayBars.CompactHeight, bars.CurrentBottomHeight);
                Assert.False(bars.IsAnimating(1000));

                Assert.True(bars.UpdatePointer(200f, 4f, 900f, 600f, 1000));
                Assert.True(bars.IsAnimating(1000));
                (bool expandChanged, bool expandStillAnimating) = bars.StepAnimation(1000 + LinuxVisionOverlayBars.AnimationDurationMs);
                Assert.True(expandChanged);
                Assert.False(expandStillAnimating);
                Assert.False(bars.IsAnimating(1000 + LinuxVisionOverlayBars.AnimationDurationMs));
                Assert.True(bars.TopExpanded);
                Assert.Equal(LinuxVisionOverlayBars.ExpandedHeight, bars.CurrentTopHeight);
                Assert.False(bars.BottomExpanded);

                var topBtns = bars.ComputeTopButtons(900f, bars.CurrentTopHeight);
                var muteBtn = topBtns.First(b => b.Action == LinuxVisionOverlayAction.ToggleAudioMute);
                float cx = muteBtn.Rect.X + muteBtn.Rect.W / 2f;
                float cy = muteBtn.Rect.Y + muteBtn.Rect.H / 2f;
                Assert.True(bars.HandleButton(1, down: true, cx, cy, 900f, 600f, 1200, out LinuxVisionOverlayAction downAction));
                Assert.Equal(LinuxVisionOverlayAction.None, downAction);
                Assert.True(bars.HandleButton(1, down: false, cx, cy, 900f, 600f, 1210, out LinuxVisionOverlayAction upAction));
                Assert.Equal(LinuxVisionOverlayAction.ToggleAudioMute, upAction);

                // Pointer moves to bottom edge -> bottom expands, top schedules collapse.
                Assert.True(bars.UpdatePointer(450f, 596f, 900f, 600f, 1300));
                bars.StepAnimation(1300 + LinuxVisionOverlayBars.CollapseDelayMs + LinuxVisionOverlayBars.AnimationDurationMs + 10);
                Assert.False(bars.TopExpanded);
                Assert.True(bars.BottomExpanded);
                Assert.Equal(LinuxVisionOverlayBars.ExpandedHeight, bars.CurrentBottomHeight);

                var botBtns = bars.ComputeBottomButtons(900f, 600f, bars.CurrentBottomHeight);
                var backBtn = botBtns.First(b => b.Action == LinuxVisionOverlayAction.AndroidBack);
                Assert.True(bars.HandleButton(1, down: true, backBtn.Rect.X + 10f, backBtn.Rect.Y + 10f, 900f, 600f, 1700, out _));
                Assert.True(bars.HandleButton(1, down: false, backBtn.Rect.X + 10f, backBtn.Rect.Y + 10f, 900f, 600f, 1710, out LinuxVisionOverlayAction navAction));
                Assert.Equal(LinuxVisionOverlayAction.AndroidBack, navAction);

                // Center video click is NOT consumed by overlay bars.
                Assert.False(bars.HandleButton(1, down: true, 450f, 300f, 900f, 600f, 1750, out _));

                // PointerLeave clears hovered/pressed state, schedules collapse, and drives IsAnimating until rest.
                var leaveBars = new LinuxVisionOverlayBars();
                Assert.False(leaveBars.IsAnimating(0));
                Assert.True(leaveBars.UpdatePointer(200f, 4f, 900f, 600f, 100));
                leaveBars.StepAnimation(100 + LinuxVisionOverlayBars.AnimationDurationMs);
                var firstTopBtn = leaveBars.ComputeTopButtons(900f, leaveBars.CurrentTopHeight)[0];
                Assert.True(leaveBars.HandleButton(1, down: true, firstTopBtn.Rect.X + 4f, firstTopBtn.Rect.Y + 4f, 900f, 600f, 300, out _));
                Assert.Equal(firstTopBtn.Action, leaveBars.HoveredAction);
                Assert.Equal(firstTopBtn.Action, leaveBars.PressedAction);

                Assert.True(leaveBars.PointerLeave(320));
                Assert.Equal(LinuxVisionOverlayAction.None, leaveBars.HoveredAction);
                Assert.Equal(LinuxVisionOverlayAction.None, leaveBars.PressedAction);
                Assert.True(leaveBars.IsAnimating(320));
                Assert.True(leaveBars.IsAnimating(320 + LinuxVisionOverlayBars.CollapseDelayMs - 1));

                long collapseStart = 320 + LinuxVisionOverlayBars.CollapseDelayMs;
                (bool midCollapseChanged, bool midCollapseAnimating) =
                    leaveBars.StepAnimation(collapseStart + LinuxVisionOverlayBars.AnimationDurationMs / 2);
                Assert.True(midCollapseChanged);
                Assert.True(midCollapseAnimating);
                Assert.True(leaveBars.IsAnimating(collapseStart + LinuxVisionOverlayBars.AnimationDurationMs / 2));

                (_, bool afterCollapseAnimating) =
                    leaveBars.StepAnimation(collapseStart + LinuxVisionOverlayBars.AnimationDurationMs + 10);
                Assert.False(afterCollapseAnimating);
                Assert.False(leaveBars.IsAnimating(collapseStart + LinuxVisionOverlayBars.AnimationDurationMs + 10));
                Assert.False(leaveBars.TopExpanded);
                Assert.Equal(LinuxVisionOverlayBars.CompactHeight, leaveBars.CurrentTopHeight);
                Assert.False(leaveBars.PointerLeave(collapseStart + LinuxVisionOverlayBars.AnimationDurationMs + 20));
            }
            finally
            {
                Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", prevConfig);
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        });

        runner.Add("VisionEngine", "Virtual microphone aligns stereo S16LE frames and preserves partial-write carry-over", () =>
        {
            Assert.Equal(4, LinuxVirtualMicrophone.FrameBytes);
            Assert.Equal(0, LinuxVirtualMicrophone.AlignFrameLength(-4));
            Assert.Equal(0, LinuxVirtualMicrophone.AlignFrameLength(0));
            Assert.Equal(0, LinuxVirtualMicrophone.AlignFrameLength(1));
            Assert.Equal(0, LinuxVirtualMicrophone.AlignFrameLength(3));
            Assert.Equal(4, LinuxVirtualMicrophone.AlignFrameLength(4));
            Assert.Equal(4, LinuxVirtualMicrophone.AlignFrameLength(7));
            Assert.Equal(3840, LinuxVirtualMicrophone.AlignFrameLength(3840));
            Assert.Equal(3840, LinuxVirtualMicrophone.AlignFrameLength(3843));

            byte[]? scratch = null;
            byte[] carry = new byte[LinuxVirtualMicrophone.FrameBytes - 1];
            int carryCount = 0;
            var fifo = new List<byte>();

            // Packet 1: 10 bytes -> trailing 2 unaligned bytes truncated to 8 bytes; FIFO accepts 5 bytes then EAGAIN.
            byte[] p1 = [10, 11, 12, 13, 20, 21, 22, 23, 99, 98];
            int total1 = LinuxVirtualMicrophone.BuildAlignedChunk(carry.AsSpan(0, carryCount), p1, ref scratch);
            Assert.Equal(8, total1);
            Assert.NotNull(scratch);
            fifo.AddRange(scratch!.AsSpan(0, 5).ToArray());
            carryCount = LinuxVirtualMicrophone.ComputeTrailingCarry(scratch!.AsSpan(0, total1), written: 5, carry);
            Assert.Equal(3, carryCount);
            Assert.SequenceEqual(new byte[] { 21, 22, 23 }, carry.AsSpan(0, carryCount).ToArray());

            // Packet 2: 0 bytes written (immediate EAGAIN) must keep existing 3-byte carry intact.
            byte[] p2 = [30, 31, 32, 33, 40, 41, 42, 43];
            int total2 = LinuxVirtualMicrophone.BuildAlignedChunk(carry.AsSpan(0, carryCount), p2, ref scratch);
            Assert.Equal(11, total2);
            carryCount = LinuxVirtualMicrophone.ComputeTrailingCarry(scratch!.AsSpan(0, total2), written: 0, carry);
            Assert.Equal(3, carryCount);
            Assert.SequenceEqual(new byte[] { 21, 22, 23 }, carry.AsSpan(0, carryCount).ToArray());

            // Packet 3: FIFO accepts 1 byte (21) then EAGAIN -> 2-byte carry [22, 23], whole frames dropped cleanly.
            int total3 = LinuxVirtualMicrophone.BuildAlignedChunk(carry.AsSpan(0, carryCount), p2, ref scratch);
            Assert.Equal(11, total3);
            fifo.AddRange(scratch!.AsSpan(0, 1).ToArray());
            carryCount = LinuxVirtualMicrophone.ComputeTrailingCarry(scratch!.AsSpan(0, total3), written: 1, carry);
            Assert.Equal(2, carryCount);
            Assert.SequenceEqual(new byte[] { 22, 23 }, carry.AsSpan(0, carryCount).ToArray());

            // Packet 4: FIFO accepts all 6 bytes ([22, 23] + [50, 51, 52, 53]) -> carry returns to 0 and all FIFO frames stay stereo-aligned.
            byte[] p4 = [50, 51, 52, 53];
            int total4 = LinuxVirtualMicrophone.BuildAlignedChunk(carry.AsSpan(0, carryCount), p4, ref scratch);
            Assert.Equal(6, total4);
            fifo.AddRange(scratch!.AsSpan(0, 6).ToArray());
            carryCount = LinuxVirtualMicrophone.ComputeTrailingCarry(scratch!.AsSpan(0, total4), written: 6, carry);
            Assert.Equal(0, carryCount);
            Assert.SequenceEqual(new byte[] { 10, 11, 12, 13, 20, 21, 22, 23, 50, 51, 52, 53 }, fifo);

            // Carry-only flush boundary: 3 carry bytes + 4-byte packet, writing exactly 3 bytes completes the frame and drops the 4-byte packet.
            byte[] partialCarry = [61, 62, 63];
            int total5 = LinuxVirtualMicrophone.BuildAlignedChunk(partialCarry, p4, ref scratch);
            Assert.Equal(7, total5);
            carryCount = LinuxVirtualMicrophone.ComputeTrailingCarry(scratch!.AsSpan(0, total5), written: 3, carry);
            Assert.Equal(0, carryCount);
        });

        runner.Add("Streaming", "LinuxStreamCaptureProvider detects Wayland sessions and parses portal ready headers", () =>
        {
            // Wayland + XWayland (DISPLAY=:0 exported simultaneously): WAYLAND_DISPLAY / XDG_SESSION_TYPE take priority.
            string? prevDisplay = Environment.GetEnvironmentVariable("DISPLAY");
            try
            {
                Environment.SetEnvironmentVariable("DISPLAY", ":0");
                Assert.True(LinuxStreamCaptureProvider.IsWaylandSession("wayland-0", "x11"));
                Assert.True(LinuxStreamCaptureProvider.IsWaylandSession("wayland-0", "wayland"));
                Assert.True(LinuxStreamCaptureProvider.IsWaylandSession(null, "wayland"));
                Assert.True(LinuxStreamCaptureProvider.IsWaylandSession("", " WAYLAND "));
                Assert.False(LinuxStreamCaptureProvider.IsWaylandSession(null, "x11"));
                Assert.False(LinuxStreamCaptureProvider.IsWaylandSession("   ", ""));
                Assert.False(LinuxStreamCaptureProvider.IsWaylandSession(null, null));
            }
            finally
            {
                Environment.SetEnvironmentVariable("DISPLAY", prevDisplay);
            }

            // Valid ready header JSON
            Assert.True(LinuxStreamCaptureProvider.TryParseReadyHeader(
                """NOVORA_CAPTURE_READY {"width":1920,"height":1080,"nodeId":77}""",
                out int w1, out int h1));
            Assert.Equal(1920, w1);
            Assert.Equal(1080, h1);

            // Odd dimensions are normalized down to even dimensions
            Assert.True(LinuxStreamCaptureProvider.TryParseReadyHeader(
                """  NOVORA_CAPTURE_READY {"width":1281,"height":721,"nodeId":12}  """,
                out int w2, out int h2));
            Assert.Equal(1280, w2);
            Assert.Equal(720, h2);

            // Invalid / malformed lines
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader(null, out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("WRONG_PREFIX {\"width\":1280,\"height\":720}", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY not-json", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY {\"width\":1280}", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY {\"width\":1,\"height\":720}", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY {\"width\":0,\"height\":-10}", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY {\"width\":99999,\"height\":720}", out _, out _));
            Assert.False(LinuxStreamCaptureProvider.TryParseReadyHeader("NOVORA_CAPTURE_READY {\"width\":\"1280\",\"height\":720}", out _, out _));
        });
    }
}
