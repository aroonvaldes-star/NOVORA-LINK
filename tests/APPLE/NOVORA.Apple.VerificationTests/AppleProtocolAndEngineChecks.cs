using System.IO.Pipes;
using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using NOVORA.Control;
using NOVORA.ExInEngine;
using NOVORA.Integration;
using NOVORA.LinkEngine.Recovery;
using NOVORA.Linux.Control;
using NOVORA.Linux.ExIn;
using NOVORA.Linux.Files;
using NOVORA.Linux.VisionEngine;
using NOVORA.Localization;
using NOVORA.Streaming;
using NOVORA.Tests.Common;

namespace NOVORA.Apple.VerificationTests;

internal static class AppleProtocolAndEngineChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("AppleControl", "AutoConnectPolicy filters macOS utun VPN interfaces and prefers physical en0", () =>
        {
            Assert.True(LinuxAutoConnectPolicy.IsVirtualInterface("utun0"));
            Assert.True(LinuxAutoConnectPolicy.IsVirtualInterface("utun3"));
            Assert.False(LinuxAutoConnectPolicy.IsVirtualInterface("en0"));

            var candidates = new[]
            {
                new LanCandidate("utun3", IPAddress.Parse("10.8.0.2"), HasGateway: false, NetworkInterfaceType.Unknown),
                new LanCandidate("en0", IPAddress.Parse("192.168.1.33"), HasGateway: true, NetworkInterfaceType.Wireless80211)
            };

            LanCandidate? chosen = LinuxAutoConnectPolicy.ChooseLan(candidates, current: null);
            Assert.NotNull(chosen);
            Assert.Equal("en0", chosen!.InterfaceName);

            Assert.Equal("USB", LinuxConnectionSelection.Resolve(null, usbAuthorized: true, lanAuthorized: true, activeCapture: null));
            Assert.Equal("LAN", LinuxConnectionSelection.Resolve("USB", usbAuthorized: false, lanAuthorized: true, activeCapture: null));
        });

        runner.AddAsync("AppleControl", "ControlProtocol, TrustStore, and LinkProtocol function identically in NOVORA-LINK.macOS", async () =>
        {
            using var ms = new MemoryStream();
            var reply = new ControlReply(ControlProtocol.Version, Id: 11, Success: true, Message: "macOS OK");
            await ControlProtocol.WriteAsync(ms, reply, CancellationToken.None);
            ms.Position = 0;
            ControlReply readReply = await ControlProtocol.ReadAsync<ControlReply>(ms, CancellationToken.None);
            Assert.Equal(reply, readReply);

            string token = new('C', 64);
            string auth = LinuxLinkProtocol.CreateDataAuthentication(token);
            Assert.Equal($"NOVORA-LINK|2|DATA|{token}", auth);
            Assert.Equal(TimeSpan.FromSeconds(4), LERecoveryPolicy.DefaultLE.GetReconnectDelayLE(3));

            string dir = Path.Combine(Path.GetTempPath(), "novora-apple-trust-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var store = new LinuxTrustStore(dir);
                (string id, string deviceToken) = store.Enroll("Android Companion");
                Assert.True(store.Authenticate(id, deviceToken));
                if (!OperatingSystem.IsWindows())
                    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite,
                        File.GetUnixFileMode(Path.Combine(dir, "control-trust.json")));
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        });

        runner.AddAsync("AppleFilesV2", "FILES v2 duplex transfer verifies SHA-256 end-to-end in NOVORA-LINK.macOS", async () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "novora-apple-filesv2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string source = Path.Combine(root, "clip.txt");
                byte[] bytes = Encoding.UTF8.GetBytes("NOVORA-APPLE-FILES-V2\n" + new string('M', 65_536));
                await File.WriteAllBytesAsync(source, bytes);
                byte[] expectedHash = SHA256.HashData(bytes);

                var storage = new NLControlFileStorageV2(Path.Combine(root, "inbox"));
                (DuplexPipe left, DuplexPipe right) = DuplexPipe.CreatePair();
                using (left)
                using (right)
                {
                    await using var sender = new NLControlFileTransferV2(left, storage: null, generation: 3);
                    await using var receiver = new NLControlFileTransferV2(right, storage: storage, generation: 3);

                    var done = new TaskCompletionSource<NLFileTransferResultV2>(TaskCreationOptions.RunContinuationsAsynchronously);
                    receiver.Received += r => done.TrySetResult(r);

                    await sender.StartAsync();
                    await receiver.StartAsync();

                    Guid id = Guid.NewGuid();
                    var metadata = new NLFileMetadataV2("clip.txt", bytes.LongLength, "Documentos/clip.txt");
                    await using FileStream srcStream = File.OpenRead(source);
                    NLFileTransferResultV2 sent = await sender.SendAsync(id, metadata, srcStream);
                    NLFileTransferResultV2 received = await done.Task.WaitAsync(TimeSpan.FromSeconds(5));

                    Assert.Equal(id, sent.TransferId);
                    Assert.SequenceEqual(expectedHash, received.Sha256);
                    Assert.True(File.Exists(received.Destination!));
                }
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        });

        runner.Add("AppleExIn", "ExInEngine HID protocol, trigger scaling, and input translation work in NOVORA-LINK.macOS", () =>
        {
            string report = ExInHidProtocol.Report(1, [0x01, 0x02, 0x03]);
            Assert.Equal("{\"id\":1,\"command\":\"report\",\"report\":[1,2,3]}", report);

            var state = new ExInState(0, 0, 0, 0, LeftTrigger: 8000, RightTrigger: 12000, Buttons: ExInButtons.South);
            ExInState scaled = ExInGameTriggerSensitivity.ScaleVE(state, 1.5);
            Assert.Equal((short)12000, scaled.LeftTrigger);
            Assert.Equal((short)18000, scaled.RightTrigger);

            var input = new LinuxVisionInput();
            int emitted = 0;
            input.Frame += _ => emitted++;
            input.UpdateViewport(new VideoSession(1080, 1920, 0, 4 * 1024 * 1024), 540, 960, 1080, 1920);
            Assert.True(input.Button(1, true, 270, 480));
            input.ReleaseAll();
            Assert.True(emitted >= 2);
        });

        runner.Add("AppleParity", "Overlay bars, ExIn UiMouseSensitivity, NLLocalization, and streaming persistence work in NOVORA-LINK.macOS", () =>
        {
            // LinuxVisionOverlayBars hover, click, PointerLeave, and animation parity
            var bars = new LinuxVisionOverlayBars();
            Assert.Equal(LinuxVisionOverlayBars.CompactHeight, bars.CurrentTopHeight);
            Assert.False(bars.IsAnimating(100));

            Assert.True(bars.UpdatePointer(240f, 4f, 900f, 600f, 100));
            Assert.True(bars.IsAnimating(100));
            (_, bool expandingDone) = bars.StepAnimation(100 + LinuxVisionOverlayBars.AnimationDurationMs);
            Assert.False(expandingDone);
            Assert.True(bars.TopExpanded);
            Assert.Equal(LinuxVisionOverlayBars.ExpandedHeight, bars.CurrentTopHeight);

            var topBtn = bars.ComputeTopButtons(900f, bars.CurrentTopHeight)
                .First(b => b.Action == LinuxVisionOverlayAction.ToggleFullscreen);
            Assert.True(bars.HandleButton(1, down: true, topBtn.Rect.X + 4f, topBtn.Rect.Y + 4f, 900f, 600f, 300, out _));
            Assert.True(bars.HandleButton(1, down: false, topBtn.Rect.X + 4f, topBtn.Rect.Y + 4f, 900f, 600f, 310, out LinuxVisionOverlayAction triggered));
            Assert.Equal(LinuxVisionOverlayAction.ToggleFullscreen, triggered);
            Assert.False(bars.HandleButton(1, down: true, 450f, 300f, 900f, 600f, 320, out _));

            Assert.True(bars.UpdatePointer(240f, 4f, 900f, 600f, 340));
            Assert.True(bars.PointerLeave(360));
            Assert.Equal(LinuxVisionOverlayAction.None, bars.HoveredAction);
            Assert.Equal(LinuxVisionOverlayAction.None, bars.PressedAction);
            Assert.True(bars.IsAnimating(360));
            bars.StepAnimation(360 + LinuxVisionOverlayBars.CollapseDelayMs + LinuxVisionOverlayBars.AnimationDurationMs + 10);
            Assert.False(bars.TopExpanded);
            Assert.Equal(LinuxVisionOverlayBars.CompactHeight, bars.CurrentTopHeight);

            // LinuxExInSettings UiMouseSensitivity clamping [5..40] and legacy 0 -> 20 migration
            string tempDir = Path.Combine(Path.GetTempPath(), "novora-apple-parity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                string exinPath = Path.Combine(tempDir, "exin.json");
                new LinuxExInSettings(UiMouseSensitivity: 95).Save(exinPath);
                Assert.Equal(40, LinuxExInSettings.Load(exinPath).UiMouseSensitivity);

                new LinuxExInSettings(UiMouseSensitivity: 1).Save(exinPath);
                Assert.Equal(5, LinuxExInSettings.Load(exinPath).UiMouseSensitivity);

                File.WriteAllText(exinPath, """{"Enabled":true,"PointerSensitivity":20,"UiMouseSensitivity":0,"GameStickSensitivity":85,"GameTriggerSensitivity":0}""");
                LinuxExInSettings migrated = LinuxExInSettings.Load(exinPath);
                Assert.Equal(20, migrated.UiMouseSensitivity);
                Assert.Equal(100, migrated.GameTriggerSensitivity);
                Assert.True(migrated.VibrationEnabled);
                Assert.Equal(100, migrated.VibrationIntensity);

                (migrated with { VibrationEnabled = false, VibrationIntensity = 65 })
                    .WithPaddleMappings(new ExInPaddleMappings(ExInButtons.South, ExInButtons.None, ExInButtons.North, ExInButtons.West))
                    .Save(exinPath);
                LinuxExInSettings reloadedExIn = LinuxExInSettings.Load(exinPath);
                Assert.False(reloadedExIn.VibrationEnabled);
                Assert.Equal(65, reloadedExIn.VibrationIntensity);
                Assert.Equal(ExInButtons.South, reloadedExIn.ToPaddleMappings().P1);
                Assert.Equal(ExInButtons.North, reloadedExIn.ToPaddleMappings().P3);

                // NLStreamSettingsStore atomic persistence with encrypted secrets & named profiles
                string streamPath = Path.Combine(tempDir, "streaming.json");
                var streamStore = new NLStreamSettingsStore(streamPath);
                streamStore.Save(new NLStreamSettings
                {
                    Mode = NLStreamMode.Rtmp,
                    RtmpUrl = "rtmp://live.example/app",
                    RtmpKey = "apple-secret-key",
                    ObsPassword = "apple-secret-pass",
                    BitrateKbps = 5000,
                    Fps = 60
                });
                string rawStreamJson = File.ReadAllText(streamPath);
                Assert.False(rawStreamJson.Contains("apple-secret-key", StringComparison.Ordinal));
                Assert.False(rawStreamJson.Contains("apple-secret-pass", StringComparison.Ordinal));
                Assert.Contains("enc:v1:", rawStreamJson);
                NLStreamSettings loadedStream = streamStore.Load();
                Assert.Equal(5000, loadedStream.BitrateKbps);
                Assert.Equal(60, loadedStream.Fps);
                Assert.Equal("apple-secret-key", loadedStream.RtmpKey);
                Assert.Equal("apple-secret-pass", loadedStream.ObsPassword);

                NLStreamSettingsCatalog appleCatalog = streamStore.SaveProfile("Mac Studio", loadedStream);
                Assert.Equal("Mac Studio", appleCatalog.ActiveProfileName);
                Assert.Equal("apple-secret-key", streamStore.LoadCatalog().Profiles.Single(p => p.Name == "Mac Studio").Settings.RtmpKey);
                Assert.False(streamStore.DeleteProfile("Mac Studio").Profiles.Any(p => p.Name == "Mac Studio"));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }

            // NLLocalization parity
            Assert.Equal("en", NLLocalization.Normalize(" en "));
            Assert.Equal("es", NLLocalization.Normalize("de"));
            string previousLanguage = NLLocalization.CurrentLanguage;
            try
            {
                NLLocalization.SetLanguage("en");
                Assert.Equal("en", NLLocalization.CurrentLanguage);
                Assert.True(NLLocalization.IsEnglish);
                Assert.Equal("Settings", NLLocalization.T("Ajustes", "Settings"));

                NLLocalization.SetLanguage("es");
                Assert.Equal("es", NLLocalization.CurrentLanguage);
                Assert.False(NLLocalization.IsEnglish);
                Assert.Equal("Ajustes", NLLocalization.T("Ajustes", "Settings"));
            }
            finally
            {
                NLLocalization.SetLanguage(previousLanguage);
            }

            Assert.True(NLControlWebSocketStream.IsRelayHost(NLControlWebSocketStream.DefaultRelayBaseUrl));
            Assert.False(NLControlWebSocketStream.IsRelayHost("192.168.1.33"));
        });
    }

    private sealed class DuplexPipe : Stream
    {
        private readonly AnonymousPipeServerStream _writer;
        private readonly AnonymousPipeClientStream _reader;

        private DuplexPipe(AnonymousPipeServerStream writer, AnonymousPipeClientStream reader)
        {
            _writer = writer;
            _reader = reader;
        }

        public static (DuplexPipe Left, DuplexPipe Right) CreatePair()
        {
            var aOut = new AnonymousPipeServerStream(PipeDirection.Out);
            var bIn = new AnonymousPipeClientStream(PipeDirection.In, aOut.GetClientHandleAsString());
            var bOut = new AnonymousPipeServerStream(PipeDirection.Out);
            var aIn = new AnonymousPipeClientStream(PipeDirection.In, bOut.GetClientHandleAsString());
            return (new DuplexPipe(aOut, aIn), new DuplexPipe(bOut, bIn));
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => _writer.Flush();
        public override Task FlushAsync(CancellationToken ct) => _writer.FlushAsync(ct);
        public override int Read(byte[] buffer, int offset, int count) => _reader.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => _reader.ReadAsync(buffer, ct);
        public override void Write(byte[] buffer, int offset, int count) => _writer.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => _writer.WriteAsync(buffer, ct);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _writer.Dispose();
                _reader.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
