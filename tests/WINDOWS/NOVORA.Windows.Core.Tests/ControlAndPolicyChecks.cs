using System.Net;
using System.Net.WebSockets;
using NOVORA.Control;
using NOVORA.Localization;
using NOVORA.Service;
using NOVORA.Tests.Common;

namespace NOVORA.Windows.Core.Tests;

internal static class ControlAndPolicyChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("Control", "Acceleration profile resolves Windows shared D3D11VA, optional CUVID, and software fallback", () =>
        {
            Assert.Equal("d3d11va", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Nvidia, "windows"));
            Assert.Equal("d3d11va", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Intel, "windows"));
            Assert.Equal("d3d11va", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Amd, "windows"));
            Assert.Equal(string.Empty, NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Apple, "windows"));

            Assert.SequenceEqual(["d3d11va", "cuvid", "software"], NLAccelerationProfile.BackendsFor(NLAccelerationVendor.Nvidia, "windows"));
            Assert.SequenceEqual(["d3d11va", "software"], NLAccelerationProfile.BackendsFor(NLAccelerationVendor.Intel, "windows"));
            Assert.SequenceEqual(["d3d11va", "software"], NLAccelerationProfile.BackendsFor(NLAccelerationVendor.Amd, "windows"));

            // Unimplemented Windows qsv/amf must not be accepted as active Windows decode backends.
            Assert.Equal(string.Empty, NLAccelerationProfile.NormalizeBackend("windows", NLAccelerationVendor.Intel, "qsv"));
            Assert.Equal(string.Empty, NLAccelerationProfile.NormalizeBackend("windows", NLAccelerationVendor.Amd, "amf"));

            // Linux and macOS profiles remain untouched.
            Assert.Equal("cuda", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Nvidia, "linux"));
            Assert.Equal("qsv", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Intel, "linux"));
            Assert.Equal("vaapi", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Amd, "linux"));
            Assert.Equal("videotoolbox", NLAccelerationProfile.HardwareBackend(NLAccelerationVendor.Apple, "macos"));

            NLAccelerationChoice nvidiaBalanced = NLAccelerationProfile.Select("windows", "NVIDIA GeForce RTX", "Balanced", NLAccelerationMode.Automatic);
            Assert.True(nvidiaBalanced.UsesHardware, "Balanced on NVIDIA Windows must allow hardware.");
            Assert.Equal("d3d11va", nvidiaBalanced.Backend);
            Assert.Equal("D3D11VA", nvidiaBalanced.BackendLabel);

            NLAccelerationChoice amdBalanced = NLAccelerationProfile.Select("windows", "AMD Radeon RX", "Balanced", NLAccelerationMode.Automatic);
            Assert.True(amdBalanced.UsesHardware);
            Assert.Equal("d3d11va", amdBalanced.Backend);

            NLAccelerationChoice mobileEconomy = NLAccelerationProfile.Select("windows", "NVIDIA GeForce RTX", "MobileEconomy", NLAccelerationMode.Automatic);
            Assert.False(mobileEconomy.UsesHardware, "MobileEconomy must stay on software.");
            Assert.Equal("software", mobileEconomy.Backend);

            NLAccelerationChoice customWithoutProfile = NLAccelerationProfile.Select("windows", "NVIDIA GeForce RTX", "Balanced", NLAccelerationMode.Custom, custom: null);
            Assert.False(customWithoutProfile.UsesHardware, "Custom mode without a custom profile must never reuse hardware.");

            NLAccelerationCustomProfile? customCuvid = NLAccelerationProfile.CreateCustom("windows", "NVIDIA", "cuda");
            Assert.NotNull(customCuvid);
            Assert.Equal("cuvid", customCuvid!.Backend);

            NLAccelerationCustomProfile? customD3D11 = NLAccelerationProfile.CreateCustom("windows", "Intel", "d3d11va");
            Assert.NotNull(customD3D11);
            Assert.Equal("d3d11va", customD3D11!.Backend);
        });

        runner.Add("Control", "USB auto-connect policy tracks serial, transport identity, pause, and retry", () =>
        {
            var policy = new NLControlUsbAutoPolicy();
            Assert.True(policy.Observe("R58M1234", connected: true, wifi: true, adbOnline: true, transportIdentity: "R58M1234|transport_id:7"));
            long epoch1 = policy.Epoch;
            Assert.True(policy.TryBegin(blocked: false));
            Assert.False(policy.TryBegin(blocked: false), "Second begin without retry must be ignored.");
            Assert.True(policy.IsCurrent("R58M1234", epoch1));

            policy.Pause();
            Assert.False(policy.IsCurrent("R58M1234", epoch1));
            Assert.False(policy.TryBegin(blocked: false));

            policy.Retry();
            Assert.True(policy.TryBegin(blocked: false));

            string adbOutput = "List of devices attached\nR58M1234 device usb:1-2 product:foo transport_id:7\n192.168.1.9:5555 offline\n";
            HashSet<string> online = NLControlUsbAutoPolicy.ParseOnline(adbOutput);
            Assert.True(online.Contains("R58M1234"));
            Assert.False(online.Contains("192.168.1.9:5555"));
            Assert.Equal("R58M1234|transport_id:7", NLControlUsbAutoPolicy.ParseTransportIdentity(adbOutput, "R58M1234"));

            string selected = NLControlUsbAutoPolicy.SelectPhysicalSerial(
                [new NLControlUsbCandidate("R58M1234", true, false), new NLControlUsbCandidate("192.168.1.9:5555", true, true)],
                online,
                selectedSerial: null);
            Assert.Equal("R58M1234", selected);
        });

        runner.Add("Control", "Dynamic USB recovery bounds attempts to 3 and respects authorization timeout", () =>
        {
            var clock = new ManualTimeProvider();
            var recovery = new NLControlUsbRecovery(clock);
            recovery.Observe("usb-1");

            Assert.True(recovery.TryBegin());
            Assert.False(recovery.AuthorizationExpired(authorized: false));
            clock.Advance(TimeSpan.FromSeconds(20));
            Assert.True(recovery.AuthorizationExpired(authorized: false));
            Assert.True(recovery.ShouldRetry(authorized: false, sessionEnded: false));

            Assert.True(recovery.TryBegin());
            Assert.False(recovery.ShouldRetry(authorized: true, sessionEnded: false));
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.False(recovery.ShouldRetry(authorized: false, sessionEnded: true));
            clock.Advance(TimeSpan.FromSeconds(2));
            Assert.True(recovery.ShouldRetry(authorized: false, sessionEnded: true));

            Assert.True(recovery.TryBegin());
            Assert.True(recovery.Exhausted);
            Assert.False(recovery.TryBegin());

            Assert.Equal(TimeSpan.FromSeconds(0), NLControlLanAutoPolicy.RetryDelay(0));
            Assert.Equal(TimeSpan.FromSeconds(1), NLControlLanAutoPolicy.RetryDelay(1));
            Assert.Equal(TimeSpan.FromSeconds(8), NLControlLanAutoPolicy.RetryDelay(4));
            Assert.Equal(TimeSpan.FromSeconds(15), NLControlLanAutoPolicy.RetryDelay(9));
            Assert.Equal("192.168.1.50", NLControlLanAutoPolicy.ChooseAddress(["10.0.0.2", "192.168.1.50"], "192.168.1.50"));
            Assert.Equal("10.0.0.2", NLControlLanAutoPolicy.ChooseAddress(["10.0.0.2", "192.168.1.50"], "192.168.1.99"));
        });

        runner.Add("Control", "LAN invitation validates private IPv4, expiry window, and hex secrets", () =>
        {
            string hex64 = new('A', 64);
            long validExpiry = DateTimeOffset.UtcNow.AddSeconds(60).ToUnixTimeSeconds();

            var ok = new NLControlLanInvitation(1, "192.168.1.25", 27215, hex64, hex64, validExpiry);
            ok.Validate();

            var loopback = new NLControlLanInvitation(1, "127.0.0.1", 27215, hex64, hex64, validExpiry);
            Assert.Throws<InvalidDataException>(() => loopback.Validate(allowLoopback: false));
            loopback.Validate(allowLoopback: true);

            var publicIp = new NLControlLanInvitation(1, "8.8.8.8", 27215, hex64, hex64, validExpiry);
            Assert.Throws<InvalidDataException>(() => publicIp.Validate(allowLoopback: true));

            var expired = new NLControlLanInvitation(1, "10.0.0.5", 27215, hex64, hex64, DateTimeOffset.UtcNow.AddSeconds(-5).ToUnixTimeSeconds());
            Assert.Throws<InvalidDataException>(() => expired.Validate());
        });

        runner.Add("Control", "Capture policy session enforces sequence monotonicity, bounds, and rollback", () =>
        {
            int appliedBitrate = 8_000_000;
            int appliedFps = 60;
            bool failFps = false;

            var caps = new NLControlNetworkCapabilities(Version: 1, LiveVideoBitrate: true, CaptureFramePacing: true, MobileData: true);
            var session = new NLControlCapturePolicySession(
                generation: 42,
                initialBitrate: 8_000_000,
                initialFps: 60,
                capabilities: caps,
                setBitrate: b => { appliedBitrate = b; return true; },
                setFps: f => { if (failFps) return false; appliedFps = f; return true; },
                mobileData: true);

            NLControlCapturePolicyAck ok = session.Apply(new NLControlCapturePolicy(42, 1, 2_000_000, 30));
            Assert.True(ok.Accepted);
            Assert.Equal(2_000_000, appliedBitrate);
            Assert.Equal(30, appliedFps);

            NLControlCapturePolicyAck stale = session.Apply(new NLControlCapturePolicy(42, 1, 1_000_000, 24));
            Assert.False(stale.Accepted);

            NLControlCapturePolicyAck overCap = session.Apply(new NLControlCapturePolicy(42, 2, 12_000_000, 60));
            Assert.False(overCap.Accepted);

            failFps = true;
            NLControlCapturePolicyAck rollback = session.Apply(new NLControlCapturePolicy(42, 3, 500_000, 15));
            Assert.False(rollback.Accepted);
            Assert.Equal(2_000_000, appliedBitrate, "Bitrate must roll back when FPS setter fails.");

            session.Close();
            Assert.False(session.Apply(new NLControlCapturePolicy(42, 4, 1_000_000, 30)).Accepted);
        });

        runner.Add("Control", "Frame pacer, keyframe gate, pointer geometry, and video size fit", () =>
        {
            var clock = new ManualTimeProvider();
            var pacer = new NLControlCaptureFramePacer(30, clock);
            Assert.True(pacer.TryPresent());
            Assert.False(pacer.TryPresent(), "Immediate second frame at same timestamp must be skipped.");
            clock.Advance(pacer.UntilNextPresentation);
            Assert.True(pacer.TryPresent(deferred: true), "Deferred frame after UntilNextPresentation must present.");
            Assert.Equal(2L, pacer.FramesSeen);
            Assert.Equal(2L, pacer.FramesPresented);

            var gate = new NLControlKeyframeGate(clock);
            Assert.True(gate.TryRequest());
            Assert.True(gate.Pending);
            Assert.False(gate.TryRequest(), "Keyframe requests must coalesce within 1 second.");
            gate.ObserveKeyFrame();
            Assert.False(gate.Pending);
            clock.Advance(TimeSpan.FromSeconds(1));
            Assert.True(gate.TryRequest());

            Assert.True(NLControlPointerGeometry.TryMap(
                clientX: 960, clientY: 540,
                outputWidth: 1920, outputHeight: 1080,
                frameWidth: 1080, frameHeight: 1920,
                rotationDegrees: 90,
                clampToViewport: false,
                verticalEdgeActivationPixels: 0,
                out NLControlPointerPosition pos));
            Assert.Equal((ushort)1920, pos.ScreenWidth);
            Assert.Equal((ushort)1080, pos.ScreenHeight);

            NLControlVideoSize fitted = NLControlVideoSize.Fit(2401, 1081, 1280);
            Assert.Equal(1280, fitted.Width);
            Assert.True(fitted.Width % 2 == 0 && fitted.Height % 2 == 0, "Encoded dimensions must be even.");
        });

        runner.Add("Control", "Mobile data profiles enforce floors and session byte budgets", () =>
        {
            NLControlMobileLimits extreme = NLControlMobileData.Limits(NLControlMobileProfile.Extreme);
            Assert.True(extreme.Capture);
            Assert.Equal(120_000, extreme.Bitrate);
            Assert.Equal(5, extreme.Fps);
            Assert.Equal(480, extreme.MaxSize);
            Assert.False(extreme.Audio);

            NLControlMobileLimits economy = NLControlMobileData.Limits(NLControlMobileProfile.Economy);
            Assert.Equal(250_000, economy.Bitrate);
            Assert.Equal(30, economy.Fps);
            Assert.Equal(720, economy.MaxSize);

            NLControlMobileLimits controlOnly = NLControlMobileData.Limits(NLControlMobileProfile.ControlOnly);
            Assert.False(controlOnly.Capture);
            Assert.Equal(100_000, NLControlMobileData.MinimumBitrate(mobileNegotiated: true));
            Assert.Equal(250_000, NLControlMobileData.MinimumBitrate(mobileNegotiated: false));
        });

        runner.AddAsync("Control", "Relay bridge opens host rooms before returning LE and VE offers (no 404 race)", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var relay = new LoopbackRelayServer();
            relay.Start();

            using var tcpEcho = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            tcpEcho.Start();
            int echoPort = ((System.Net.IPEndPoint)tcpEcho.LocalEndpoint).Port;
            Task echoLoop = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        using var client = await tcpEcho.AcceptTcpClientAsync(cts.Token);
                        using var stream = client.GetStream();
                        byte[] buf = new byte[256];
                        int n = await stream.ReadAsync(buf, cts.Token);
                        if (n > 0) await stream.WriteAsync(buf.AsMemory(0, n), cts.Token);
                    }
                    catch { break; }
                }
            });

            // 1. LinkEngine relay bridge: host must already be open when offer returns
            string leToken = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            string leOffer = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                Port = echoPort,
                Fingerprint = leToken,
                Token = leToken,
                Transport = "LAN"
            });
            string bridgedLe = await NLControlWebSocketStream.BridgeLinkOfferToRelayAsync(leOffer, cts.Token, relay.BaseUrl);
            using (var doc = System.Text.Json.JsonDocument.Parse(bridgedLe))
                Assert.Equal(relay.BaseUrl, doc.RootElement.GetProperty("Host").GetString());

            using (var peer = await NLControlWebSocketStream.ConnectPeerAsync(relay.BaseUrl, "le-" + leToken[..24], cts.Token))
            {
                byte[] ping = System.Text.Encoding.UTF8.GetBytes("NOVORA-LE-RELAY");
                await peer.WriteAsync(ping, cts.Token);
                byte[] reply = new byte[ping.Length];
                int total = 0;
                while (total < reply.Length)
                {
                    int r = await peer.ReadAsync(reply.AsMemory(total), cts.Token);
                    Assert.True(r > 0, "Expected echoed bytes from LE relay bridge.");
                    total += r;
                }
                Assert.Equal("NOVORA-LE-RELAY", System.Text.Encoding.UTF8.GetString(reply));
            }

            // 2. VisionEngine relay bridge: all mandatory channels open before offer returns
            string sid = "abcdef0123456789abcdef0123456789";
            string veOffer = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                SessionId = sid,
                Video = new { Port = echoPort, Token = leToken, Channel = "VIDEO" },
                Control = new { Port = echoPort, Token = leToken, Channel = "CONTROL" }
            });
            string bridgedVe = await NLControlWebSocketStream.BridgeVeOfferToRelayAsync(veOffer, cts.Token, relay.BaseUrl);
            using (var doc = System.Text.Json.JsonDocument.Parse(bridgedVe))
                Assert.Equal(relay.BaseUrl, doc.RootElement.GetProperty("Host").GetString());

            foreach (string ch in new[] { "video", "control" })
            {
                using var peer = await NLControlWebSocketStream.ConnectPeerAsync(relay.BaseUrl, $"ve-{ch}-{sid[..24]}", cts.Token);
                byte[] msg = System.Text.Encoding.UTF8.GetBytes("VE-" + ch);
                await peer.WriteAsync(msg, cts.Token);
                byte[] reply = new byte[msg.Length];
                int total = 0;
                while (total < reply.Length)
                {
                    int r = await peer.ReadAsync(reply.AsMemory(total), cts.Token);
                    Assert.True(r > 0, $"Expected echoed bytes for VE {ch} channel.");
                    total += r;
                }
                Assert.Equal("VE-" + ch, System.Text.Encoding.UTF8.GetString(reply));
            }

            cts.Cancel();
            tcpEcho.Stop();
            try { await echoLoop; } catch { }
        });

        runner.Add("Control", "WebSocket relay host classifier accepts wss URLs and rejects LAN IPs or invalid hosts", () =>
        {
            Assert.True(NLControlWebSocketStream.IsRelayHost(NLControlWebSocketStream.DefaultRelayBaseUrl));
            Assert.True(NLControlWebSocketStream.IsRelayHost("wss://relay.example.com"));
            Assert.True(NLControlWebSocketStream.IsRelayHost("WSS://relay.example.com:8443/v1"));

            Assert.False(NLControlWebSocketStream.IsRelayHost("ws://127.0.0.1:8080"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("https://novora-relay.aroonvaldes.workers.dev"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("192.168.1.25"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("127.0.0.1"));
            Assert.False(NLControlWebSocketStream.IsRelayHost("wss://"));
            Assert.False(NLControlWebSocketStream.IsRelayHost(""));
            Assert.False(NLControlWebSocketStream.IsRelayHost("   "));
            Assert.False(NLControlWebSocketStream.IsRelayHost(null));
        });

        runner.AddAsync("Control", "Relay bridge degrades gracefully when optional Files channel fails and fails on mandatory channels", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var tcpEcho = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            tcpEcho.Start();
            int echoPort = ((System.Net.IPEndPoint)tcpEcho.LocalEndpoint).Port;
            Task echoLoop = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        using var client = await tcpEcho.AcceptTcpClientAsync(cts.Token);
                        using var stream = client.GetStream();
                        byte[] buf = new byte[256];
                        int n = await stream.ReadAsync(buf, cts.Token);
                        if (n > 0) await stream.WriteAsync(buf.AsMemory(0, n), cts.Token);
                    }
                    catch { break; }
                }
            });

            string token = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            string sid = "fedcba9876543210fedcba9876543210";
            string veOfferWithFiles = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                SessionId = sid,
                Video = new { Port = echoPort, Token = token, Channel = "VIDEO" },
                Control = new { Port = echoPort, Token = token, Channel = "CONTROL" },
                Files = new { Port = echoPort, Token = token, Channel = "FILES" }
            });

            // 1. Optional Files room rejected -> offer still succeeds without Files, Video & Control remain usable
            using (var relay = new LoopbackRelayServer { RejectHostPredicate = code => code.StartsWith("ve-files-", StringComparison.Ordinal) })
            {
                relay.Start();
                string bridged = await NLControlWebSocketStream.BridgeVeOfferToRelayAsync(veOfferWithFiles, cts.Token, relay.BaseUrl);
                using (var doc = System.Text.Json.JsonDocument.Parse(bridged))
                {
                    Assert.Equal(relay.BaseUrl, doc.RootElement.GetProperty("Host").GetString());
                    Assert.True(doc.RootElement.TryGetProperty("Video", out _));
                    Assert.True(doc.RootElement.TryGetProperty("Control", out _));
                    Assert.False(doc.RootElement.TryGetProperty("Files", out _),
                        "Failed optional Files channel must be stripped from bridged VE offer.");
                }

                using var videoPeer = await NLControlWebSocketStream.ConnectPeerAsync(relay.BaseUrl, $"ve-video-{sid[..24]}", cts.Token);
                byte[] msg = System.Text.Encoding.UTF8.GetBytes("VE-OK");
                await videoPeer.WriteAsync(msg, cts.Token);
                byte[] reply = new byte[msg.Length];
                int read = await videoPeer.ReadAsync(reply, cts.Token);
                Assert.Equal(msg.Length, read);
                Assert.Equal("VE-OK", System.Text.Encoding.UTF8.GetString(reply));
            }

            // 2. Mandatory Video room rejected -> BridgeVeOfferToRelayAsync must fail
            using (var relay = new LoopbackRelayServer { RejectHostPredicate = code => code.StartsWith("ve-video-", StringComparison.Ordinal) })
            {
                relay.Start();
                await Assert.ThrowsAsync<WebSocketException>(() =>
                    NLControlWebSocketStream.BridgeVeOfferToRelayAsync(veOfferWithFiles, cts.Token, relay.BaseUrl));
            }

            cts.Cancel();
            tcpEcho.Stop();
            try { await echoLoop; } catch { }
        });

        runner.AddAsync("Control", "WebSocket stream handles fragmented text frames before and during binary reads without leaking bytes", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

            // 1. Direct NLControlWebSocketStream.ReadAsync with fragmented text frames before/during binary reads
            var frames = new Queue<(WebSocketMessageType Type, byte[] Payload, bool EndOfMessage)>();
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("__NOVORA_PEER_JOINED__"), false));
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("_EXTRA"), true));
            for (int i = 0; i < 4; i++)
                frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes(new string((char)('a' + i), 64)), i == 3));
            frames.Enqueue((WebSocketMessageType.Binary, System.Text.Encoding.UTF8.GetBytes("BIN-1-"), false));
            frames.Enqueue((WebSocketMessageType.Binary, System.Text.Encoding.UTF8.GetBytes("PART-2"), true));
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("interleaved-"), false));
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("control-frame"), true));
            frames.Enqueue((WebSocketMessageType.Binary, System.Text.Encoding.UTF8.GetBytes("BIN-3"), true));
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("__NOVORA_"), false));
            frames.Enqueue((WebSocketMessageType.Text, System.Text.Encoding.UTF8.GetBytes("PEER_JOINED__"), true));

            var scripted = new ScriptedWebSocket(frames);
            await using (var wsStream = new NLControlWebSocketStream(scripted))
            {
                byte[] expected1 = System.Text.Encoding.UTF8.GetBytes("BIN-1-PART-2");
                byte[] buf1 = new byte[expected1.Length];
                await wsStream.ReadExactlyAsync(buf1, cts.Token);
                Assert.Equal("BIN-1-PART-2", System.Text.Encoding.UTF8.GetString(buf1));

                byte[] expected2 = System.Text.Encoding.UTF8.GetBytes("BIN-3");
                byte[] buf2 = new byte[expected2.Length];
                await wsStream.ReadExactlyAsync(buf2, cts.Token);
                Assert.Equal("BIN-3", System.Text.Encoding.UTF8.GetString(buf2));

                byte[] eofBuf = new byte[16];
                int eofRead = await wsStream.ReadAsync(eofBuf, cts.Token);
                Assert.Equal(0, eofRead, "Fragmented __NOVORA_PEER_JOINED__ control frame must reassemble and return EOF.");
            }

            // 2. Oversized fragmented text frame (> 4 KiB cap) must fail cleanly without leaking
            var oversizedFrames = new Queue<(WebSocketMessageType Type, byte[] Payload, bool EndOfMessage)>();
            for (int i = 0; i < 6; i++)
                oversizedFrames.Enqueue((WebSocketMessageType.Text, new byte[1024], false));
            oversizedFrames.Enqueue((WebSocketMessageType.Text, new byte[64], true));
            await using (var oversizedStream = new NLControlWebSocketStream(new ScriptedWebSocket(oversizedFrames)))
            {
                byte[] buf = new byte[16];
                await Assert.ThrowsAsync<InvalidDataException>(async () =>
                    await oversizedStream.ReadAsync(buf, cts.Token));
            }

            // 3. End-to-end Relay bridge: fragmented noise + fragmented __NOVORA_PEER_JOINED__ before binary echo
            using var relay = new LoopbackRelayServer { SendFragmentedControlBeforeJoin = true };
            relay.Start();
            using var tcpEcho = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            tcpEcho.Start();
            int echoPort = ((IPEndPoint)tcpEcho.LocalEndpoint).Port;
            Task echoLoop = Task.Run(async () =>
            {
                try
                {
                    using var client = await tcpEcho.AcceptTcpClientAsync(cts.Token);
                    using var stream = client.GetStream();
                    byte[] buf = new byte[256];
                    int n = await stream.ReadAsync(buf, cts.Token);
                    if (n > 0) await stream.WriteAsync(buf.AsMemory(0, n), cts.Token);
                }
                catch { }
            });

            string token = "11223344556677889900aabbccddeeff11223344556677889900aabbccddeeff";
            string offer = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                Port = echoPort,
                Fingerprint = token,
                Token = token,
                Transport = "LAN"
            });
            await NLControlWebSocketStream.BridgeLinkOfferToRelayAsync(offer, cts.Token, relay.BaseUrl);
            await using (var peer = await NLControlWebSocketStream.ConnectPeerAsync(relay.BaseUrl, "le-" + token[..24], cts.Token))
            {
                byte[] ping = System.Text.Encoding.UTF8.GetBytes("CLEAN-AFTER-FRAGMENTS");
                await peer.WriteAsync(ping, cts.Token);
                byte[] reply = new byte[ping.Length];
                await peer.ReadExactlyAsync(reply, cts.Token);
                Assert.Equal("CLEAN-AFTER-FRAGMENTS", System.Text.Encoding.UTF8.GetString(reply));
            }

            cts.Cancel();
            tcpEcho.Stop();
            try { await echoLoop; } catch { }
        });

        runner.AddAsync("Control", "WebSocket stream handles concurrent WriteAsync and Dispose/DisposeAsync without ObjectDisposedException", async () =>
        {
            // 1. Synchronous Dispose() while WriteAsync is actively blocked inside SendAsync
            var blocking1 = new BlockingWriteWebSocket();
            var stream1 = new NLControlWebSocketStream(blocking1);
            Task writeTask1 = stream1.WriteAsync(new byte[] { 1, 2, 3, 4 }).AsTask();
            await blocking1.SendEntered.WaitAsync(TimeSpan.FromSeconds(5));
            stream1.Dispose();
            Assert.True(blocking1.AbortCount >= 1, "Dispose must abort the underlying WebSocket.");
            Exception? writeEx1 = null;
            try { await writeTask1; }
            catch (Exception ex) { writeEx1 = ex; }
            Assert.NotNull(writeEx1);
            Assert.False(writeEx1 is ObjectDisposedException, "Concurrent Dispose must never cause ObjectDisposedException in WriteAsync.");
            Assert.Equal(1, blocking1.DisposeCount);

            Exception? postDisposeEx = null;
            try { await stream1.WriteAsync(new byte[] { 9 }); }
            catch (Exception ex) { postDisposeEx = ex; }
            Assert.True(postDisposeEx is IOException, "WriteAsync after Dispose must fail with IOException, not ObjectDisposedException.");

            // 2. DisposeAsync() while WriteAsync is actively blocked inside SendAsync
            var blocking2 = new BlockingWriteWebSocket();
            var stream2 = new NLControlWebSocketStream(blocking2);
            Task writeTask2 = stream2.WriteAsync(new byte[] { 5, 6, 7, 8 }).AsTask();
            await blocking2.SendEntered.WaitAsync(TimeSpan.FromSeconds(5));
            await stream2.DisposeAsync();
            Assert.True(blocking2.AbortCount >= 1, "DisposeAsync must abort the underlying WebSocket.");
            Exception? writeEx2 = null;
            try { await writeTask2; }
            catch (Exception ex) { writeEx2 = ex; }
            Assert.NotNull(writeEx2);
            Assert.False(writeEx2 is ObjectDisposedException, "Concurrent DisposeAsync must never cause ObjectDisposedException in WriteAsync.");
            Assert.Equal(1, blocking2.DisposeCount);

            // 3. Race stress: concurrent writers + Dispose/DisposeAsync across 40 iterations
            for (int iter = 0; iter < 40; iter++)
            {
                var ws = new BlockingWriteWebSocket(delayMs: 2);
                var s = new NLControlWebSocketStream(ws);
                byte[] payload = [1, 2, 3];
                static async Task WriteOnceAsync(NLControlWebSocketStream stream, byte[] data)
                {
                    try { await stream.WriteAsync(data).ConfigureAwait(false); }
                    catch (ObjectDisposedException) { throw; }
                    catch (Exception) { }
                }
                Task[] writers =
                [
                    WriteOnceAsync(s, payload),
                    WriteOnceAsync(s, payload),
                    WriteOnceAsync(s, payload),
                    WriteOnceAsync(s, payload)
                ];
                if (iter % 2 == 0) s.Dispose();
                else await s.DisposeAsync();
                await Task.WhenAll(writers);
            }
        });

        runner.AddAsync("Control", "Relay host connections send random per-session X-Novora-Host-Secret headers", async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var relay = new LoopbackRelayServer();
            relay.Start();

            using var tcpEcho = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            tcpEcho.Start();
            int echoPort = ((IPEndPoint)tcpEcho.LocalEndpoint).Port;

            string token = "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";
            string leOffer = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                Port = echoPort,
                Fingerprint = token,
                Token = token,
                Transport = "LAN"
            });
            await NLControlWebSocketStream.BridgeLinkOfferToRelayAsync(leOffer, cts.Token, relay.BaseUrl);

            string sid = "1234567890abcdef1234567890abcdef";
            string veOffer = System.Text.Json.JsonSerializer.Serialize(new
            {
                Host = "127.0.0.1",
                SessionId = sid,
                Video = new { Port = echoPort, Token = token, Channel = "VIDEO" },
                Control = new { Port = echoPort, Token = token, Channel = "CONTROL" }
            });
            await NLControlWebSocketStream.BridgeVeOfferToRelayAsync(veOffer, cts.Token, relay.BaseUrl);

            string[] rooms = ["le-" + token[..24], "ve-video-" + sid[..24], "ve-control-" + sid[..24]];
            var distinctSecrets = new HashSet<string>(StringComparer.Ordinal);
            foreach (string room in rooms)
            {
                Assert.True(relay.HostSecrets.TryGetValue(room, out string? secret) && !string.IsNullOrEmpty(secret),
                    $"Missing {NLControlWebSocketStream.HostSecretHeaderName} header for room {room}.");
                Assert.Equal(32, secret!.Length);
                Assert.True(secret.All(c => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F')),
                    $"Host secret must be 32 uppercase hex chars, got '{secret}'.");
                Assert.True(distinctSecrets.Add(secret), "Each Relay /host session must send a unique random secret.");
            }

            cts.Cancel();
            tcpEcho.Stop();
        });

        runner.Add("Service", "Release version parser accepts '1.4 Release' and enforces official vs preview precedence", () =>
        {
            Assert.True(NLServiceReleaseVersion.TryParse("1.4 Release", out Version v14Release, out bool expRelease));
            Assert.False(expRelease);
            Assert.Equal(new Version(1, 4, 0, 0), v14Release);
            Assert.Equal("1.4", NLServiceReleaseVersion.PublicLabel(v14Release));

            Assert.True(NLServiceReleaseVersion.TryParse("v1.4.0 Release+meta", out Version v14Meta, out bool expMeta));
            Assert.False(expMeta);
            Assert.Equal(new Version(1, 4, 0, 0), v14Meta);

            Assert.True(NLServiceReleaseVersion.TryParse("1.4.99-preview", out _, out bool expPreview));
            Assert.True(expPreview);

            Assert.True(NLServiceReleaseVersion.ShouldOffer("1.4.99-preview", "1.4 Release"));
            Assert.False(NLServiceReleaseVersion.ShouldOffer("1.4 Release", "1.4.0"));
            Assert.False(NLServiceReleaseVersion.ShouldOffer("1.4 Release", "1.4.99-preview"));
            Assert.True(NLServiceReleaseVersion.ShouldOffer("1.4 Release", "1.5.0"));
            Assert.False(NLServiceReleaseVersion.TryParse("1.4-", out _, out _));
            Assert.False(NLServiceReleaseVersion.TryParse("", out _, out _));
        });

        runner.Add("Localization", "NLLocalization normalizes language codes, fires LanguageChanged, and selects translations", () =>
        {
            Assert.Equal("en", NLLocalization.Normalize("en"));
            Assert.Equal("en", NLLocalization.Normalize(" EN "));
            Assert.Equal("es", NLLocalization.Normalize("es"));
            Assert.Equal("es", NLLocalization.Normalize("de"));
            Assert.Equal("es", NLLocalization.Normalize(""));
            Assert.Equal("es", NLLocalization.Normalize(null));

            string previous = NLLocalization.CurrentLanguage;
            int events = 0;
            void OnChanged(object? sender, EventArgs args) => events++;
            NLLocalization.LanguageChanged += OnChanged;
            try
            {
                NLLocalization.SetLanguage("es");
                events = 0;
                Assert.Equal("es", NLLocalization.CurrentLanguage);
                Assert.False(NLLocalization.IsEnglish);
                Assert.Equal("Guardar", NLLocalization.T("Guardar", "Save"));

                NLLocalization.SetLanguage("en");
                Assert.Equal(1, events);
                Assert.Equal("en", NLLocalization.CurrentLanguage);
                Assert.True(NLLocalization.IsEnglish);
                Assert.Equal("Save", NLLocalization.T("Guardar", "Save"));

                NLLocalization.SetLanguage(" EN ");
                Assert.Equal(1, events, "Re-applying the active language must not fire LanguageChanged.");
            }
            finally
            {
                NLLocalization.LanguageChanged -= OnChanged;
                NLLocalization.SetLanguage(previous);
            }
        });
    }

    private sealed class LoopbackRelayServer : IDisposable
    {
        private readonly System.Net.HttpListener _listener = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Net.WebSockets.WebSocket> _hosts = new();
        private readonly CancellationTokenSource _stop = new();
        public System.Collections.Concurrent.ConcurrentDictionary<string, string?> HostSecrets { get; } = new(StringComparer.Ordinal);
        public string BaseUrl { get; private set; } = "";
        public Func<string, bool>? RejectHostPredicate { get; init; }
        public bool SendFragmentedControlBeforeJoin { get; init; }

        public void Start()
        {
            using var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            probe.Start();
            int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            BaseUrl = $"ws://127.0.0.1:{port}";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _ = AcceptLoopAsync();
        }

        private async Task AcceptLoopAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                System.Net.HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch { break; }
                _ = HandleAsync(ctx);
            }
        }

        private async Task HandleAsync(System.Net.HttpListenerContext ctx)
        {
            string path = ctx.Request.Url?.AbsolutePath ?? "";
            string code = ctx.Request.QueryString["code"] ?? "";
            if (!ctx.Request.IsWebSocketRequest || string.IsNullOrEmpty(code))
            {
                ctx.Response.StatusCode = 400;
                ctx.Response.Close();
                return;
            }
            if (path.EndsWith("/host", StringComparison.Ordinal))
            {
                if (RejectHostPredicate?.Invoke(code) == true)
                {
                    ctx.Response.StatusCode = 503;
                    ctx.Response.Close();
                    return;
                }
                HostSecrets[code] = ctx.Request.Headers[NLControlWebSocketStream.HostSecretHeaderName];
                var wsCtx = await ctx.AcceptWebSocketAsync(null);
                _hosts[code] = wsCtx.WebSocket;
                return;
            }
            if (path.EndsWith("/peer", StringComparison.Ordinal))
            {
                if (!_hosts.TryRemove(code, out var host) || host.State != System.Net.WebSockets.WebSocketState.Open)
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    return;
                }
                var wsCtx = await ctx.AcceptWebSocketAsync(null);
                var peer = wsCtx.WebSocket;
                if (SendFragmentedControlBeforeJoin)
                {
                    await host.SendAsync(System.Text.Encoding.UTF8.GetBytes("__NOVORA_PEER_JOINED__"), WebSocketMessageType.Text, false, _stop.Token);
                    await host.SendAsync(System.Text.Encoding.UTF8.GetBytes("_NOISE"), WebSocketMessageType.Text, true, _stop.Token);
                    for (int i = 0; i < 3; i++)
                        await host.SendAsync(System.Text.Encoding.UTF8.GetBytes(new string('X', 100)), WebSocketMessageType.Text, i == 2, _stop.Token);
                    await host.SendAsync(System.Text.Encoding.UTF8.GetBytes("__NOVORA_"), WebSocketMessageType.Text, false, _stop.Token);
                    await host.SendAsync(System.Text.Encoding.UTF8.GetBytes("PEER_JOINED__"), WebSocketMessageType.Text, true, _stop.Token);
                }
                else
                {
                    byte[] joined = System.Text.Encoding.UTF8.GetBytes("__NOVORA_PEER_JOINED__");
                    await host.SendAsync(joined, System.Net.WebSockets.WebSocketMessageType.Text, true, _stop.Token);
                }
                _ = Task.WhenAny(ForwardAsync(host, peer), ForwardAsync(peer, host));
                return;
            }
            ctx.Response.StatusCode = 404;
            ctx.Response.Close();
        }

        private async Task ForwardAsync(System.Net.WebSockets.WebSocket from, System.Net.WebSockets.WebSocket to)
        {
            byte[] buf = new byte[65536];
            try
            {
                while (!_stop.IsCancellationRequested && from.State == System.Net.WebSockets.WebSocketState.Open)
                {
                    var res = await from.ReceiveAsync(buf, _stop.Token);
                    if (res.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) break;
                    if (to.State == System.Net.WebSockets.WebSocketState.Open)
                        await to.SendAsync(new ArraySegment<byte>(buf, 0, res.Count), res.MessageType, res.EndOfMessage, _stop.Token);
                }
            }
            catch { }
        }

        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _stop.Cancel();
            try { _listener.Stop(); _listener.Close(); } catch { }
            foreach (var ws in _hosts.Values) ws.Dispose();
            _stop.Dispose();
        }
    }

    private sealed class ScriptedWebSocket : WebSocket
    {
        private readonly Queue<(WebSocketMessageType Type, byte[] Payload, bool EndOfMessage)> _frames;
        private WebSocketState _state = WebSocketState.Open;

        public ScriptedWebSocket(Queue<(WebSocketMessageType Type, byte[] Payload, bool EndOfMessage)> frames) => _frames = frames;

        public override WebSocketCloseStatus? CloseStatus => _state == WebSocketState.Closed ? WebSocketCloseStatus.NormalClosure : null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public override void Abort() => _state = WebSocketState.Aborted;

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.CloseSent;
            return Task.CompletedTask;
        }

        public override void Dispose() => _state = WebSocketState.Closed;

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken)
        {
            if (_state != WebSocketState.Open || _frames.Count == 0)
            {
                _state = WebSocketState.CloseReceived;
                return Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));
            }
            var next = _frames.Dequeue();
            next.Payload.CopyTo(buffer.Array!, buffer.Offset);
            return Task.FromResult(new WebSocketReceiveResult(next.Payload.Length, next.Type, next.EndOfMessage));
        }

        public override ValueTask<ValueWebSocketReceiveResult> ReceiveAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            if (_state != WebSocketState.Open || _frames.Count == 0)
            {
                _state = WebSocketState.CloseReceived;
                return ValueTask.FromResult(new ValueWebSocketReceiveResult(0, WebSocketMessageType.Close, true));
            }
            var next = _frames.Dequeue();
            next.Payload.CopyTo(buffer.Span);
            return ValueTask.FromResult(new ValueWebSocketReceiveResult(next.Payload.Length, next.Type, next.EndOfMessage));
        }

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;
    }

    private sealed class BlockingWriteWebSocket : WebSocket
    {
        private readonly CancellationTokenSource _abortCts = new();
        private readonly TaskCompletionSource _sendEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _delayMs;
        private int _abortCount;
        private int _disposeCount;
        private WebSocketState _state = WebSocketState.Open;

        public BlockingWriteWebSocket(int delayMs = -1) => _delayMs = delayMs;

        public Task SendEntered => _sendEntered.Task;
        public int AbortCount => Volatile.Read(ref _abortCount);
        public int DisposeCount => Volatile.Read(ref _disposeCount);
        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;

        public override void Abort()
        {
            Interlocked.Increment(ref _abortCount);
            _state = WebSocketState.Aborted;
            try { _abortCts.Cancel(); } catch (ObjectDisposedException) { }
        }

        public override Task CloseAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.Closed;
            try { _abortCts.Cancel(); } catch (ObjectDisposedException) { }
            return Task.CompletedTask;
        }

        public override Task CloseOutputAsync(WebSocketCloseStatus closeStatus, string? statusDescription, CancellationToken cancellationToken)
        {
            _state = WebSocketState.CloseSent;
            return Task.CompletedTask;
        }

        public override void Dispose()
        {
            Interlocked.Increment(ref _disposeCount);
            _state = WebSocketState.Closed;
            try { _abortCts.Cancel(); } catch (ObjectDisposedException) { }
        }

        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken cancellationToken) =>
            Task.FromResult(new WebSocketReceiveResult(0, WebSocketMessageType.Close, true));

        public override Task SendAsync(ArraySegment<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            SendCoreAsync(cancellationToken);

        public override ValueTask SendAsync(ReadOnlyMemory<byte> buffer, WebSocketMessageType messageType, bool endOfMessage, CancellationToken cancellationToken) =>
            new(SendCoreAsync(cancellationToken));

        private async Task SendCoreAsync(CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _disposeCount) > 0)
                throw new ObjectDisposedException(nameof(BlockingWriteWebSocket));
            _sendEntered.TrySetResult();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _abortCts.Token);
            if (_delayMs >= 0)
            {
                try { await Task.Delay(_delayMs, linked.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (_abortCts.IsCancellationRequested) { }
                if (_state != WebSocketState.Open)
                    throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "Aborted.");
                return;
            }
            try { await Task.Delay(Timeout.InfiniteTimeSpan, linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (_abortCts.IsCancellationRequested) { }
            throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "Aborted.");
        }
    }
}
