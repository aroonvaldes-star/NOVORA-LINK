using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using NOVORA.Linux;
using NOVORA.Linux.Control;
using NOVORA.Linux.VisionEngine;
using NOVORA.Tests.Common;

namespace NOVORA.Linux.VerificationTests;

internal static class LinuxPlatformAndControlChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("Platform", "PlatformRuntime resolves Linux paths, avares URI, and Unix private modes", () =>
        {
            Assert.Equal("Linux", PlatformRuntime.PlatformName);
            Assert.Equal("Videos", PlatformRuntime.DefaultRecordingFolderName);
            Assert.Equal("NOVORA-LINK.Linux", PlatformRuntime.AssemblyName);
            Assert.Equal("avares://novora-link.linux/Assets/novora.ico", PlatformRuntime.AvaresUri("Assets/novora.ico").ToString());

            string tempRoot = Path.Combine(Path.GetTempPath(), "novora-linux-xdg-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            string? prevConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            string? prevData = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            string? prevState = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            try
            {
                Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(tempRoot, "cfg"));
                Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(tempRoot, "data"));
                Environment.SetEnvironmentVariable("XDG_STATE_HOME", Path.Combine(tempRoot, "state"));

                Assert.Equal(Path.Combine(tempRoot, "cfg", "novora-link-linux"), PlatformRuntime.GetConfigDirectory());
                Assert.Equal(Path.Combine(tempRoot, "data", "NOVORA-LINK"), PlatformRuntime.GetDataDirectory());
                Assert.Equal(Path.Combine(tempRoot, "state", "novora-link-linux"), PlatformRuntime.GetStateDirectory());

                string privateDir = Path.Combine(tempRoot, "private");
                Directory.CreateDirectory(privateDir);
                PlatformRuntime.ApplyPrivateDirectoryPermissions(privateDir);
                if (!OperatingSystem.IsWindows())
                {
                    UnixFileMode dirMode = File.GetUnixFileMode(privateDir);
                    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, dirMode);
                }

                string privateFile = Path.Combine(privateDir, "secret.json");
                File.WriteAllText(privateFile, "{}");
                PlatformRuntime.ApplyPrivateFilePermissions(privateFile);
                if (!OperatingSystem.IsWindows())
                {
                    UnixFileMode fileMode = File.GetUnixFileMode(privateFile);
                    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, fileMode);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", prevConfig);
                Environment.SetEnvironmentVariable("XDG_DATA_HOME", prevData);
                Environment.SetEnvironmentVariable("XDG_STATE_HOME", prevState);
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
        });

        runner.AddAsync("Control", "ControlProtocol round-trips framed JSON and rejects invalid frame sizes", async () =>
        {
            using var ms = new MemoryStream();
            var req = new ControlRequest(ControlProtocol.Version, Id: 7, Action: "status", Value: "ok", Revision: 3);
            await ControlProtocol.WriteAsync(ms, req, CancellationToken.None);
            ms.Position = 0;

            ControlRequest decoded = await ControlProtocol.ReadAsync<ControlRequest>(ms, CancellationToken.None);
            Assert.Equal(req, decoded);

            using var badStream = new MemoryStream([0x00, 0x10, 0x00, 0x00]); // 1 MiB > MaxFrame (64 KiB)
            await Assert.ThrowsAsync<InvalidDataException>(
                () => ControlProtocol.ReadAsync<ControlRequest>(badStream, CancellationToken.None));
        });

        runner.Add("Control", "LinuxTrustStore persists TLS identity with 0600 permissions and blocks corruption", () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "novora-linux-trust-" + Guid.NewGuid().ToString("N"));
            try
            {
                string fingerprint;
                string id;
                string token;

                using (var store = new LinuxTrustStore(dir))
                {
                    fingerprint = store.Fingerprint;
                    Assert.Equal(64, fingerprint.Length);
                    Assert.True(fingerprint.All(Uri.IsHexDigit));

                    (id, token) = store.Enroll("Android Test Phone");
                    Assert.True(store.Contains(id));
                    Assert.True(store.Authenticate(id, token));
                    Assert.False(store.Authenticate(id, new string('F', 64)));
                    Assert.Equal(1, store.Devices.Count);
                }

                string trustFile = Path.Combine(dir, "control-trust.json");
                if (!OperatingSystem.IsWindows())
                    Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(trustFile));

                using (var reopened = new LinuxTrustStore(dir))
                {
                    Assert.Equal(fingerprint, reopened.Fingerprint);
                    Assert.True(reopened.Authenticate(id, token));
                    reopened.Revoke(id);
                    Assert.False(reopened.Authenticate(id, token));
                }

                File.WriteAllText(trustFile, "{corrupt json");
                Assert.Throws<Exception>(() =>
                {
                    using var _ = new LinuxTrustStore(dir);
                });
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        });

        runner.Add("Control", "AutoConnectPolicy filters virtual interfaces, prefers physical LAN, and guards USB routing", () =>
        {
            Assert.True(LinuxAutoConnectPolicy.IsVirtualInterface("docker0"));
            Assert.True(LinuxAutoConnectPolicy.IsVirtualInterface("tailscale0"));
            Assert.True(LinuxAutoConnectPolicy.IsVirtualInterface("virbr0"));
            Assert.False(LinuxAutoConnectPolicy.IsVirtualInterface("enp3s0"));
            Assert.False(LinuxAutoConnectPolicy.IsVirtualInterface("wlan0"));

            var candidates = new[]
            {
                new LanCandidate("docker0", IPAddress.Parse("172.17.0.1"), HasGateway: false, NetworkInterfaceType.Ethernet),
                new LanCandidate("wlan0", IPAddress.Parse("192.168.1.40"), HasGateway: true, NetworkInterfaceType.Wireless80211),
                new LanCandidate("enp3s0", IPAddress.Parse("192.168.1.20"), HasGateway: true, NetworkInterfaceType.Ethernet)
            };

            LanCandidate? chosen = LinuxAutoConnectPolicy.ChooseLan(candidates, current: null);
            Assert.NotNull(chosen);
            Assert.Equal("enp3s0", chosen!.InterfaceName);

            LanCandidate? sticky = LinuxAutoConnectPolicy.ChooseLan(candidates, current: IPAddress.Parse("192.168.1.40"));
            Assert.Equal("wlan0", sticky!.InterfaceName);

            var usb1 = new AdbDevice("SER1", "device", "Pixel", IsUsb: true);
            var usb2 = new AdbDevice("SER2", "device", "Galaxy", IsUsb: true);

            UsbAutoPlan startPlan = LinuxAutoConnectPolicy.DecideUsb(new UsbAutoState(
                [usb1], null, false, false, TimeSpan.Zero, false, false, null, new HashSet<string>(), 0, true));
            Assert.Equal(UsbAutoDecision.Start, startPlan.Decision);
            Assert.Equal("SER1", startPlan.Device?.Serial);

            UsbAutoPlan ambiguous = LinuxAutoConnectPolicy.DecideUsb(new UsbAutoState(
                [usb1, usb2], null, false, false, TimeSpan.Zero, false, false, null, new HashSet<string>(), 0, true));
            Assert.Equal(UsbAutoDecision.WaitAmbiguous, ambiguous.Decision);

            UsbAutoPlan lanBusy = LinuxAutoConnectPolicy.DecideUsb(new UsbAutoState(
                [usb1], null, false, false, TimeSpan.Zero, LanAuthorized: true, LanBusy: true, null, new HashSet<string>(), 0, true));
            Assert.Equal(UsbAutoDecision.WaitLanBusy, lanBusy.Decision);

            UsbAutoPlan gaveUp = LinuxAutoConnectPolicy.DecideUsb(new UsbAutoState(
                [usb1], null, false, false, TimeSpan.Zero, false, false, null, new HashSet<string>(),
                LinuxAutoConnectPolicy.MaxUsbBootstrapAttempts, true));
            Assert.Equal(UsbAutoDecision.WaitGaveUp, gaveUp.Decision);
        });

        runner.Add("Control", "ConnectionSelection preserves active capture route and prefers USB when both authorized", () =>
        {
            Assert.Equal("LAN", LinuxConnectionSelection.Resolve("USB", true, true, activeCapture: "LAN"));
            Assert.Equal("USB", LinuxConnectionSelection.Resolve(null, true, true, activeCapture: null));
            Assert.Equal("LAN", LinuxConnectionSelection.Resolve("LAN", true, true, activeCapture: null));
            Assert.Equal("LAN", LinuxConnectionSelection.Resolve("USB", usbAuthorized: false, lanAuthorized: true, activeCapture: null));
            Assert.Null(LinuxConnectionSelection.Resolve("USB", false, false, null));
        });

        runner.AddAsync("Control", "LinuxLanLinkGateway does not ban on slot saturation and bounds tracked peers", async () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "novora-linux-gw-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var store = new LinuxTrustStore(dir);
                await using var gateway = new LinuxLanLinkGateway(
                    IPAddress.Loopback,
                    store,
                    targetPort: 27184,
                    allowLoopback: true,
                    maxConcurrentHandshakes: 1,
                    maxTrackedPeers: 8);
                LanLinkOffer offer = gateway.Start();

                using var holder = new TcpClient(AddressFamily.InterNetwork);
                await holder.ConnectAsync(IPAddress.Loopback, offer.Port);
                await Task.Delay(75);

                // Saturate the single handshake slot repeatedly; rejected peers must not be banned.
                byte[] probe = new byte[1];
                for (int i = 0; i < 7; i++)
                {
                    using var extra = new TcpClient(AddressFamily.InterNetwork);
                    await extra.ConnectAsync(IPAddress.Loopback, offer.Port);
                    try
                    {
                        using var readCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
                        _ = await extra.GetStream().ReadAsync(probe, readCts.Token);
                    }
                    catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException) { }
                }

                Assert.False(gateway.IsPeerBlocked(IPAddress.Loopback));
                holder.Close();

                // Verify tracked peers map stays bounded via eviction of oldest inactive entries.
                for (int i = 1; i <= 20; i++)
                {
                    IPAddress ip = IPAddress.Parse($"10.20.0.{i}");
                    Assert.True(gateway.TryEnterPeer(ip, out LinuxLanLinkGateway.PeerState? peer) && peer is not null);
                    LinuxLanLinkGateway.ExitPeer(peer!, authenticated: true, recordFailure: false);
                }
                Assert.True(gateway.TrackedPeerCount <= 8);

                // Verify auth failures still trigger lockout while recordFailure=false does not.
                IPAddress candidate = IPAddress.Parse("10.20.1.99");
                for (int i = 0; i < 6; i++)
                {
                    Assert.True(gateway.TryEnterPeer(candidate, out LinuxLanLinkGateway.PeerState? peer) && peer is not null);
                    LinuxLanLinkGateway.ExitPeer(peer!, authenticated: false, recordFailure: false);
                }
                Assert.False(gateway.IsPeerBlocked(candidate));

                for (int i = 0; i < 5; i++)
                {
                    Assert.True(gateway.TryEnterPeer(candidate, out LinuxLanLinkGateway.PeerState? peer) && peer is not null);
                    LinuxLanLinkGateway.ExitPeer(peer!, authenticated: false, recordFailure: true);
                }
                Assert.True(gateway.IsPeerBlocked(candidate));
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        });

        runner.AddAsync("VisionEngine", "LinuxVisionLanChannel guards expired offers and awaits accept loop on DisposeAsync", async () =>
        {
            string dir = Path.Combine(Path.GetTempPath(), "novora-linux-velan-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var store = new LinuxTrustStore(dir);
                var channel = new LinuxVisionLanChannel(
                    IPAddress.Loopback,
                    store.Certificate,
                    LinuxVisionLanChannelKind.Video,
                    allowLoopback: true);

                // Expired Prepare fails cleanly with InvalidDataException.
                Assert.Throws<InvalidDataException>(() =>
                    channel.Prepare("session-expired-1", DateTimeOffset.UtcNow.AddSeconds(-1)));

                // Offer that expires before AcceptAsync must fail with InvalidDataException, not ArgumentOutOfRangeException.
                DateTimeOffset shortExpiry = DateTimeOffset.UtcNow.AddMilliseconds(60);
                LinuxVisionLanEndpoint shortEndpoint = channel.Prepare("session-expired-2", shortExpiry);
                await Task.Delay(100);
                await Assert.ThrowsAsync<InvalidDataException>(() =>
                    channel.AcceptAsync("session-expired-2", shortEndpoint, shortExpiry, CancellationToken.None));

                // DisposeAsync while AcceptAsync is active cancels and awaits the accept loop cleanly.
                DateTimeOffset liveExpiry = DateTimeOffset.UtcNow.AddSeconds(30);
                LinuxVisionLanEndpoint liveEndpoint = channel.Prepare("session-live-dispose", liveExpiry);
                Task<Stream> acceptTask = channel.AcceptAsync(
                    "session-live-dispose", liveEndpoint, liveExpiry, CancellationToken.None);
                await Task.Delay(50);

                await channel.DisposeAsync();
                await Assert.ThrowsAsync<OperationCanceledException>(() => acceptTask);

                // Second DisposeAsync is idempotent.
                await channel.DisposeAsync();
            }
            finally
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
        });
    }
}
