using System.Diagnostics;
using NOVORA.Control;
using NOVORA.LinkEngine.Metrics;
using NOVORA.LinkEngine.Network;
using NOVORA.LinkEngine.Recovery;
using NOVORA.Tests.Common;

namespace NOVORA.Windows.Core.Tests;

internal static class LinkEngineChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("LinkEngine", "Recovery policy computes bounded exponential backoff", () =>
        {
            LERecoveryPolicy policy = LERecoveryPolicy.DefaultLE;
            Assert.Equal(TimeSpan.FromSeconds(1), policy.GetReconnectDelayLE(0));
            Assert.Equal(TimeSpan.FromSeconds(1), policy.GetReconnectDelayLE(1));
            Assert.Equal(TimeSpan.FromSeconds(2), policy.GetReconnectDelayLE(2));
            Assert.Equal(TimeSpan.FromSeconds(4), policy.GetReconnectDelayLE(3));
            Assert.Equal(TimeSpan.FromSeconds(8), policy.GetReconnectDelayLE(4));
            Assert.Equal(TimeSpan.FromSeconds(8), policy.GetReconnectDelayLE(20));
        });

        runner.AddAsync("LinkEngine", "Relay policy protocol builds IPC config and session validates matched ACKs", async () =>
        {
            var wanPolicy = new NLNetworkPolicy(
                Revision: 2,
                Generation: 5,
                LinkKey: "usb:R58M1234",
                Domain: NLNetworkDomain.Internet,
                Mode: NLNetworkPolicyMode.Adaptive,
                FromAndroidBytesPerSecond: 10_000_000,
                ToAndroidBytesPerSecond: 20_000_000);

            var grant = new NLNetworkGrant(
                Revision: 2,
                Generation: 5,
                LinkKey: "usb:R58M1234",
                Domain: NLNetworkDomain.Internet,
                Direction: NLNetworkDirection.FromAndroid,
                TrafficClass: NLNetworkTrafficClass.Interactive,
                BytesPerSecond: 4_000_000,
                BurstBytes: 16384,
                ValidUntilTicks: 0);

            string configLine = LERelayPolicyProtocol.BuildConfiguration([wanPolicy], [grant]);
            Assert.True(configLine.StartsWith("LE_CONFIG ", StringComparison.Ordinal));

            var overBudget = grant with { BytesPerSecond = 15_000_000 };
            Assert.Throws<ArgumentException>(() => LERelayPolicyProtocol.BuildConfiguration([wanPolicy], [overBudget]));

            var session = new LERelayPolicySession();
            Assert.False(session.IsReady);
            Assert.True(session.HandleLine("LE_READY {\"v\":1,\"shaping\":true,\"fairQueues\":true,\"queueTelemetry\":true}"));
            Assert.True(session.IsReady);

            string? written = null;
            bool applied = await session.ApplyAsync(
                configLine,
                (line, _) =>
                {
                    written = line;
                    string ackJson = line["LE_CONFIG ".Length..].TrimEnd('}') + ",\"accepted\":true}";
                    session.HandleLine("LE_CONFIG_ACK " + ackJson);
                    return Task.CompletedTask;
                },
                CancellationToken.None,
                TimeSpan.FromSeconds(2));

            Assert.True(applied);
            Assert.Equal(configLine, written);

            session.Reset();
            Assert.False(session.IsReady, "Reset must invalidate readiness for subsequent relay restarts.");
        });

        runner.Add("LinkEngine", "Relay QoS parser validates samples and rejects malformed snapshots", () =>
        {
            string qosLine = "LE_QOS {\"v\":1,\"revision\":2,\"generation\":5,\"sequence\":1,\"linkKey\":\"usb:R58M1234\",\"mode\":\"Adaptive\",\"windowSeconds\":1.0,\"samples\":[{\"domain\":\"Internet\",\"direction\":\"FromAndroid\",\"source\":\"Pipeline\",\"usefulBytes\":4096,\"protocolBytes\":128,\"queueBytes\":0,\"dropped\":0,\"queueAgeP95Ms\":1.5,\"writeWaitP95Ms\":0.8,\"valid\":true}]}";
            Assert.True(LERelayPolicyProtocol.TryReadQos(qosLine, receivedAtTicks: 123456, out LERelayQosSnapshot? snapshot));
            Assert.NotNull(snapshot);
            Assert.Equal(1, snapshot!.Samples.Count);
            Assert.Equal(4096L, snapshot.Samples[0].UsefulBytes);

            Assert.False(LERelayPolicyProtocol.TryReadQos("LE_QOS {\"v\":2}", 0, out _));
            Assert.False(LERelayPolicyProtocol.TryReadQos("BAD_PREFIX {}", 0, out _));

            // b2dce18: linkKey bound is 256 chars (256 accepted, 257 rejected)
            string key256 = new('k', 256);
            string qos256 = "LE_QOS {\"v\":1,\"revision\":2,\"generation\":5,\"sequence\":1,\"linkKey\":\"" + key256 + "\",\"mode\":\"Adaptive\",\"windowSeconds\":1.0,\"samples\":[{\"domain\":\"Internet\",\"direction\":\"FromAndroid\",\"source\":\"Pipeline\",\"usefulBytes\":64,\"protocolBytes\":0,\"queueBytes\":0,\"dropped\":0,\"queueAgeP95Ms\":null,\"writeWaitP95Ms\":null,\"valid\":true}]}";
            Assert.True(LERelayPolicyProtocol.TryReadQos(qos256, receivedAtTicks: 999, out LERelayQosSnapshot? snapshot256));
            Assert.NotNull(snapshot256);
            Assert.Equal(256, snapshot256!.LinkKey.Length);

            string key257 = new('k', 257);
            string qos257 = "LE_QOS {\"v\":1,\"revision\":2,\"generation\":5,\"sequence\":1,\"linkKey\":\"" + key257 + "\",\"mode\":\"Adaptive\",\"windowSeconds\":1.0,\"samples\":[{\"domain\":\"Internet\",\"direction\":\"FromAndroid\",\"source\":\"Pipeline\",\"usefulBytes\":64,\"protocolBytes\":0,\"queueBytes\":0,\"dropped\":0,\"queueAgeP95Ms\":null,\"writeWaitP95Ms\":null,\"valid\":true}]}";
            Assert.False(LERelayPolicyProtocol.TryReadQos(qos257, receivedAtTicks: 999, out _));
        });

        runner.Add("LinkEngine", "Relay acknowledgement parser enforces accepted/rejected revision bounds and reason length", () =>
        {
            Assert.True(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":false,\"revision\":0,\"generation\":0,\"reason\":\"parse\"}",
                out LERelayPolicyAcknowledgement? parseReject));
            Assert.NotNull(parseReject);
            Assert.False(parseReject!.Accepted);
            Assert.Equal(0L, parseReject.Revision);
            Assert.Equal(0L, parseReject.Generation);
            Assert.Equal("parse", parseReject.Reason);

            string reason256 = new('r', 256);
            Assert.True(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":false,\"revision\":0,\"generation\":0,\"reason\":\"" + reason256 + "\"}",
                out LERelayPolicyAcknowledgement? maxReasonAck));
            Assert.NotNull(maxReasonAck);
            Assert.Equal(256, maxReasonAck!.Reason!.Length);

            string reason257 = new('r', 257);
            Assert.False(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":false,\"revision\":0,\"generation\":0,\"reason\":\"" + reason257 + "\"}",
                out _), "Reason longer than 256 characters must be rejected.");

            Assert.False(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":true,\"revision\":0,\"generation\":1}",
                out _), "Accepted ACK with revision 0 must be rejected.");
            Assert.False(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":true,\"revision\":1,\"generation\":0}",
                out _), "Accepted ACK with generation 0 must be rejected.");
            Assert.False(LERelayPolicyProtocol.TryReadAcknowledgement(
                "LE_CONFIG_ACK {\"v\":1,\"accepted\":false,\"revision\":-1,\"generation\":0}",
                out _), "Rejected ACK with negative revision must be rejected.");
        });

        runner.AddAsync("LinkEngine", "Relay policy session resolves immediately as false on revision-0 parse rejection ACK", async () =>
        {
            var wanPolicy = new NLNetworkPolicy(
                Revision: 3,
                Generation: 7,
                LinkKey: "usb:R58M1234",
                Domain: NLNetworkDomain.Internet,
                Mode: NLNetworkPolicyMode.Adaptive,
                FromAndroidBytesPerSecond: 10_000_000,
                ToAndroidBytesPerSecond: 20_000_000);
            string configLine = LERelayPolicyProtocol.BuildConfiguration([wanPolicy], []);

            var session = new LERelayPolicySession();
            Assert.True(session.HandleLine("LE_READY {\"v\":1,\"shaping\":true,\"fairQueues\":true,\"queueTelemetry\":true}"));

            var watch = Stopwatch.StartNew();
            bool applied = await session.ApplyAsync(
                configLine,
                (_, _) =>
                {
                    Assert.True(session.HandleLine("LE_CONFIG_ACK {\"v\":1,\"accepted\":false,\"revision\":0,\"generation\":0,\"reason\":\"parse\"}"));
                    return Task.CompletedTask;
                },
                CancellationToken.None,
                TimeSpan.FromSeconds(5));
            watch.Stop();

            Assert.False(applied, "Revision-0 rejected ACK must resolve ApplyAsync as false.");
            Assert.True(watch.ElapsedMilliseconds < 1000,
                $"Expected immediate rejection well under 5s timeout, took {watch.ElapsedMilliseconds} ms.");

            // Session must remain usable for subsequent accepted configs after a rejection
            bool recovered = await session.ApplyAsync(
                configLine,
                (line, _) =>
                {
                    string ackJson = line["LE_CONFIG ".Length..].TrimEnd('}') + ",\"accepted\":true}";
                    session.HandleLine("LE_CONFIG_ACK " + ackJson);
                    return Task.CompletedTask;
                },
                CancellationToken.None,
                TimeSpan.FromSeconds(2));
            Assert.True(recovered);
        });

        runner.Add("LinkEngine", "Session measurements compute live throughput and ignore counter resets", () =>
        {
            var measurements = new LESessionMeasurements();
            var t0 = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
            Assert.True(measurements.Begin("session-1", "USB", t0));
            Assert.False(measurements.Begin("session-1", "USB", t0));

            Assert.False(measurements.Observe("session-1", new LERelayTrafficSnapshot(t0.AddSeconds(1), 1_000, 2_000, 10, 20), t0.AddSeconds(1)));
            Assert.True(measurements.Observe("session-1", new LERelayTrafficSnapshot(t0.AddSeconds(2), 1_001_000, 3_002_000, 100, 200), t0.AddSeconds(2)));
            Assert.True(measurements.UploadMbps is > 7.9 and < 8.1, $"Expected ~8 Mbps upload, got {measurements.UploadMbps}");
            Assert.True(measurements.DownloadMbps is > 23.9 and < 24.1, $"Expected ~24 Mbps download, got {measurements.DownloadMbps}");

            // Simulated relay restart with counters reset to 0 must never produce negative throughput
            Assert.False(measurements.Observe("session-1", new LERelayTrafficSnapshot(t0.AddSeconds(3), 500, 500, 5, 5), t0.AddSeconds(3)));
            Assert.Null(measurements.UploadMbps);
            Assert.Null(measurements.DownloadMbps);
        });
    }
}
