using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using NOVORA.LinkEngine.Metrics;
using NOVORA.LinkEngine.Network;
using NOVORA.LinkEngine.Recovery;
using NOVORA.Linux.Control;
using NOVORA.Linux.Files;
using NOVORA.Tests.Common;

namespace NOVORA.Linux.VerificationTests;

internal static class LinuxFilesAndLinkChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.AddAsync("LinkEngine", "LinuxLinkProtocol validates 64-hex session tokens and round-trips CONTROL frames", async () =>
        {
            string token = new('B', 64);
            Assert.True(LinuxLinkProtocol.IsToken(token));
            Assert.False(LinuxLinkProtocol.IsToken("short"));
            Assert.False(LinuxLinkProtocol.IsToken(new string('Z', 64)));

            string auth = LinuxLinkProtocol.CreateDataAuthentication(token);
            Assert.Equal($"NOVORA-LINK|2|DATA|{token}", auth);
            Assert.True(LinuxLinkProtocol.IsDataAuthenticationAck("NOVORA-LINK|2|DATA|ACK\n"));
            Assert.False(LinuxLinkProtocol.IsDataAuthenticationAck("NOVORA-LINK|2|DATA|DENY"));

            using var ms = new MemoryStream();
            await LinuxLinkProtocol.WriteFrameAsync(ms, auth, CancellationToken.None);
            ms.Position = 0;
            string roundTrip = await LinuxLinkProtocol.ReadFrameAsync(ms, CancellationToken.None);
            Assert.Equal(auth, roundTrip);

            Assert.Equal(TimeSpan.FromSeconds(8), LERecoveryPolicy.DefaultLE.GetReconnectDelayLE(10));

            var measurements = new LESessionMeasurements();
            var t0 = new DateTimeOffset(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);
            Assert.True(measurements.Begin("linux-le-1", "LAN", t0));
            Assert.False(measurements.Observe("linux-le-1", new LERelayTrafficSnapshot(t0.AddSeconds(1), 0, 0, 0, 0), t0.AddSeconds(1)));
            Assert.True(measurements.Observe("linux-le-1", new LERelayTrafficSnapshot(t0.AddSeconds(2), 500_000, 1_500_000, 100, 200), t0.AddSeconds(2)));
            Assert.True(measurements.DownloadMbps is > 11.9 and < 12.1);
        });

        runner.AddAsync("FilesV2", "Linux FILES v2 full duplex transfer commits verified payload", async () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "novora-linux-filesv2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string src = Path.Combine(root, "sample.json");
                byte[] payload = Encoding.UTF8.GetBytes("{\"novora\":\"linux-files-v2\",\"ok\":true}\n" + new string('X', 80_000));
                await File.WriteAllBytesAsync(src, payload);
                byte[] expectedHash = SHA256.HashData(payload);

                var storage = new NLControlFileStorageV2(Path.Combine(root, "inbox"));
                (DuplexPipe left, DuplexPipe right) = DuplexPipe.CreatePair();
                using (left)
                using (right)
                {
                    await using var sender = new NLControlFileTransferV2(left, storage: null, generation: 2);
                    await using var receiver = new NLControlFileTransferV2(right, storage: storage, generation: 2);

                    var receivedTcs = new TaskCompletionSource<NLFileTransferResultV2>(TaskCreationOptions.RunContinuationsAsynchronously);
                    receiver.Received += result => receivedTcs.TrySetResult(result);

                    await sender.StartAsync();
                    await receiver.StartAsync();

                    Guid id = Guid.NewGuid();
                    var metadata = new NLFileMetadataV2("sample.json", payload.LongLength, "Documentos/sample.json");
                    await using FileStream srcStream = File.OpenRead(src);
                    NLFileTransferResultV2 sent = await sender.SendAsync(id, metadata, srcStream);
                    NLFileTransferResultV2 received = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

                    Assert.Equal(id, sent.TransferId);
                    Assert.SequenceEqual(expectedHash, sent.Sha256);
                    Assert.SequenceEqual(expectedHash, received.Sha256);
                    Assert.NotNull(received.Destination);
                    Assert.True(File.Exists(received.Destination!));
                    Assert.SequenceEqual(payload, await File.ReadAllBytesAsync(received.Destination!));
                }
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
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
