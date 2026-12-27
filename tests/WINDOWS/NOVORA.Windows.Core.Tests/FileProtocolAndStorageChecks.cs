using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using NOVORA.Control;
using NOVORA.Tests.Common;

namespace NOVORA.Windows.Core.Tests;

internal static class FileProtocolAndStorageChecks
{
    public static void Register(VerificationRunner runner)
    {
        runner.Add("FilesV2", "Storage classifies extensions, blocks reserved Windows names, and resolves collisions", () =>
        {
            Assert.Equal("Imagenes", NLControlFileStorage.Category("photo.png"));
            Assert.Equal("Videos", NLControlFileStorage.Category("clip.mp4"));
            Assert.Equal("Audio", NLControlFileStorage.Category("track.opus"));
            Assert.Equal("Documentos", NLControlFileStorage.Category("report.pdf"));
            Assert.Equal("Comprimidos", NLControlFileStorage.Category("bundle.zip"));
            Assert.Equal("Instaladores", NLControlFileStorage.Category("LinkControl.apk"));
            Assert.Equal("Otros", NLControlFileStorage.Category("data.bin"));

            Assert.Throws<InvalidDataException>(() => NLControlFileStorage.SafeName("CON.txt"));
            Assert.Throws<InvalidDataException>(() => NLControlFileStorage.SafeName("NUL"));
            Assert.Throws<InvalidDataException>(() => NLControlFileStorage.SafeName("../escape.txt"));
            Assert.Throws<InvalidDataException>(() => NLControlFileStorage.SafeName("trailing "));

            string root = Path.Combine(Path.GetTempPath(), "novora-win-storage-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string tmp1 = Path.Combine(root, "tmp1.bin");
                string tmp2 = Path.Combine(root, "tmp2.bin");
                File.WriteAllText(tmp1, "first");
                File.WriteAllText(tmp2, "second");

                string dest1 = NLControlFileStorage.Commit(tmp1, root, "note.txt");
                string dest2 = NLControlFileStorage.Commit(tmp2, root, "note.txt");

                Assert.Equal(Path.Combine(root, "Documentos", "note.txt"), dest1);
                Assert.Equal(Path.Combine(root, "Documentos", "note (1).txt"), dest2);
                Assert.Equal("first", File.ReadAllText(dest1));
                Assert.Equal("second", File.ReadAllText(dest2));
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        });

        runner.AddAsync("FilesV2", "Protocol V2 round-trips metadata and binary frames and rejects traversal", async () =>
        {
            var meta = new NLFileMetadataV2("capture.mp4", 1024, "Videos/Trips/capture.mp4");
            byte[] encodedMeta = NLControlFileProtocolV2.EncodeMetadata(meta);
            NLFileMetadataV2 decodedMeta = NLControlFileProtocolV2.DecodeMetadata(encodedMeta);
            Assert.Equal(meta, decodedMeta);

            Assert.Throws<InvalidDataException>(() =>
                NLControlFileProtocolV2.ValidateMetadata(new NLFileMetadataV2("evil.txt", 10, "../etc/evil.txt")));
            Assert.Throws<InvalidDataException>(() =>
                NLControlFileProtocolV2.ValidateMetadata(new NLFileMetadataV2("huge.bin", NLControlFileProtocolV2.MaxFileBytes + 1)));

            Guid id = Guid.NewGuid();
            using var ms = new MemoryStream();
            var frame = new NLFileFrameV2(NLFileFrameKindV2.Begin, id, 0, encodedMeta);
            await NLControlFileProtocolV2.WriteAsync(ms, frame);
            ms.Position = 0;

            NLFileFrameV2? readBack = await NLControlFileProtocolV2.ReadAsync(ms);
            Assert.NotNull(readBack);
            Assert.Equal(NLFileFrameKindV2.Begin, readBack!.Kind);
            Assert.Equal(id, readBack.TransferId);
            Assert.SequenceEqual(encodedMeta, readBack.Payload);

            Assert.Null(await NLControlFileProtocolV2.ReadAsync(ms), "Clean EOF after last frame must return null.");
        });

        runner.AddAsync("FilesV2", "Lease coordinator enforces FIFO arbitration across local and remote transfers", async () =>
        {
            var clock = new ManualTimeProvider();
            using var coordinator = new NLControlFileLeaseCoordinatorV2(generation: 9, clock);
            Guid localId = Guid.NewGuid();
            Guid remoteId = Guid.NewGuid();

            NLFileLease localLease = await coordinator.AcquireLocalAsync(localId);
            coordinator.ConfirmLocalBegin(localId);

            NLFileLeaseGrantV2 blocked = coordinator.PollRemote(
                new NLFileLeaseRequestV2(remoteId, 9, NLFileTransferDirectionV2.AndroidToPc));
            Assert.False(blocked.Granted, "Remote transfer must wait while local lease is active.");

            Assert.True(coordinator.NotifyTerminal(localId, NLFileFrameKindV2.Complete));

            NLFileLeaseGrantV2 granted = coordinator.PollRemote(
                new NLFileLeaseRequestV2(remoteId, 9, NLFileTransferDirectionV2.AndroidToPc));
            Assert.True(granted.Granted);
            Assert.True(coordinator.ConfirmIncomingBegin(remoteId, 9));
            Assert.True(coordinator.NotifyTerminal(remoteId, NLFileFrameKindV2.Complete));
            Assert.Null(coordinator.Active);
        });

        runner.AddAsync("FilesV2", "Full duplex transfer publishes verified file with matching SHA-256", async () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "novora-win-v2-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string sourceFile = Path.Combine(root, "payload.txt");
                byte[] data = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("NOVORA-FILES-V2-CHECK-", 4096)));
                await File.WriteAllBytesAsync(sourceFile, data);
                byte[] expectedHash = SHA256.HashData(data);

                string receiveRoot = Path.Combine(root, "received");
                var storage = new NLControlFileStorageV2(receiveRoot);

                (DuplexMemoryStream left, DuplexMemoryStream right) = DuplexMemoryStream.CreatePair();
                using (left)
                using (right)
                {
                    await using var sender = new NLControlFileTransferV2(left, storage: null, generation: 1);
                    await using var receiver = new NLControlFileTransferV2(right, storage: storage, generation: 1);

                    var receivedTcs = new TaskCompletionSource<NLFileTransferResultV2>(TaskCreationOptions.RunContinuationsAsynchronously);
                    receiver.Received += result => receivedTcs.TrySetResult(result);

                    await sender.StartAsync();
                    await receiver.StartAsync();

                    Guid transferId = Guid.NewGuid();
                    var metadata = new NLFileMetadataV2("payload.txt", data.LongLength, "Documentos/payload.txt");
                    await using FileStream sourceStream = File.OpenRead(sourceFile);
                    NLFileTransferResultV2 sent = await sender.SendAsync(transferId, metadata, sourceStream);
                    NLFileTransferResultV2 received = await receivedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

                    Assert.Equal(transferId, sent.TransferId);
                    Assert.Equal(data.LongLength, sent.Length);
                    Assert.SequenceEqual(expectedHash, sent.Sha256);
                    Assert.SequenceEqual(expectedHash, received.Sha256);
                    Assert.NotNull(received.Destination);
                    Assert.True(File.Exists(received.Destination!));
                    Assert.SequenceEqual(data, await File.ReadAllBytesAsync(received.Destination!));
                }
            }
            finally
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        });

        runner.AddAsync("FilesV2", "SendAsync cleans up cleanly on unresponsive peer timeout and cancellation without unobserved exceptions", async () =>
        {
            // Flush any finalized tasks from earlier tests before monitoring unobserved exceptions
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            var unobserved = new ConcurrentBag<Exception>();
            void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
            {
                unobserved.Add(e.Exception);
                e.SetObserved();
            }

            TaskScheduler.UnobservedTaskException += OnUnobserved;
            try
            {
                var watch = Stopwatch.StartNew();

                // 1. Response timeout against unresponsive peer (exercises ReadReplyAsync cancellation + await)
                {
                    var clock = new SteppableTimeProvider();
                    (DuplexMemoryStream left, DuplexMemoryStream right) = DuplexMemoryStream.CreatePair();
                    using (left)
                    using (right)
                    {
                        await using var sender = new NLControlFileTransferV2(left, storage: null, generation: 1, clock: clock);
                        await sender.StartAsync();

                        using var payload = new MemoryStream(Encoding.UTF8.GetBytes("timeout-check"));
                        var metadata = new NLFileMetadataV2("timeout.txt", payload.Length, "Documentos/timeout.txt");
                        Task<NLFileTransferResultV2> sendTask = sender.SendAsync(Guid.NewGuid(), metadata, payload);

                        NLFileFrameV2? beginFrame = await NLControlFileProtocolV2.ReadAsync(right).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
                        Assert.NotNull(beginFrame);
                        Assert.Equal(NLFileFrameKindV2.Begin, beginFrame!.Kind);

                        await clock.WaitForActiveTimerAsync(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(2));
                        clock.Advance(TimeSpan.FromSeconds(31));

                        await Assert.ThrowsAsync<TimeoutException>(() => sendTask);
                        Assert.True(sender.IsClosed, "Response timeout must close the FILES channel.");
                        Assert.True(sender.Completion.IsFaulted);
                        _ = sender.Completion.Exception;
                    }
                }

                // 2. Caller cancellation against unresponsive peer (CancelSenderAsync cleanup times out cleanly)
                {
                    var clock = new SteppableTimeProvider();
                    (DuplexMemoryStream left, DuplexMemoryStream right) = DuplexMemoryStream.CreatePair();
                    using (left)
                    using (right)
                    {
                        await using var sender = new NLControlFileTransferV2(left, storage: null, generation: 1, clock: clock);
                        await sender.StartAsync();

                        using var userCts = new CancellationTokenSource();
                        using var payload = new MemoryStream(Encoding.UTF8.GetBytes("cancel-check"));
                        var metadata = new NLFileMetadataV2("cancel.txt", payload.Length, "Documentos/cancel.txt");
                        Task<NLFileTransferResultV2> sendTask = sender.SendAsync(Guid.NewGuid(), metadata, payload, ct: userCts.Token);

                        NLFileFrameV2? beginFrame = await NLControlFileProtocolV2.ReadAsync(right).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
                        Assert.NotNull(beginFrame);
                        Assert.Equal(NLFileFrameKindV2.Begin, beginFrame!.Kind);

                        await clock.WaitForActiveTimerAsync(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(2));
                        userCts.Cancel();

                        NLFileFrameV2? cancelFrame = await NLControlFileProtocolV2.ReadAsync(right).AsTask().WaitAsync(TimeSpan.FromSeconds(2));
                        Assert.NotNull(cancelFrame);
                        Assert.Equal(NLFileFrameKindV2.Cancel, cancelFrame!.Kind);

                        await clock.WaitForActiveTimerAsync(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(2));
                        clock.Advance(TimeSpan.FromSeconds(31));

                        await Assert.ThrowsAsync<OperationCanceledException>(() => sendTask);
                        Assert.True(sender.IsClosed, "Failed cancellation cleanup against unresponsive peer must close the channel.");
                        Assert.True(sender.Completion.IsFaulted);
                        _ = sender.Completion.Exception;
                    }
                }

                watch.Stop();
                Assert.True(watch.ElapsedMilliseconds < 500,
                    $"Expected deterministic timeout/cancellation cleanup in < 500 ms, took {watch.ElapsedMilliseconds} ms.");

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                Assert.Equal(0, unobserved.Count,
                    $"Unexpected unobserved task exception(s): {string.Join("; ", unobserved.Select(e => e.Message))}");
            }
            finally
            {
                TaskScheduler.UnobservedTaskException -= OnUnobserved;
            }
        });
    }

    private sealed class SteppableTimeProvider : TimeProvider
    {
        private readonly object _lock = new();
        private readonly List<SteppableTimer> _timers = new();
        private TaskCompletionSource<bool> _timerSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private DateTimeOffset _utcNow = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        private long _timestampTicks = 1_000_000;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override DateTimeOffset GetUtcNow() { lock (_lock) return _utcNow; }
        public override long GetTimestamp() { lock (_lock) return _timestampTicks; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new SteppableTimer(this, callback, state);
            lock (_lock)
            {
                _timers.Add(timer);
                timer.SetScheduleLocked(_timestampTicks, dueTime, period);
                SignalLocked();
            }
            return timer;
        }

        public async Task WaitForActiveTimerAsync(TimeSpan minDueTime, TimeSpan waitTimeout)
        {
            long minTicks = minDueTime.Ticks;
            using var cts = new CancellationTokenSource(waitTimeout);
            while (true)
            {
                Task signal;
                lock (_lock)
                {
                    if (_timers.Any(t => !t.Disposed && t.DueTicks != long.MaxValue && t.DueTicks - _timestampTicks >= minTicks))
                        return;
                    signal = _timerSignal.Task;
                }
                await signal.WaitAsync(cts.Token).ConfigureAwait(false);
            }
        }

        public void Advance(TimeSpan delta)
        {
            if (delta < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delta));
            List<SteppableTimer> due = new();
            lock (_lock)
            {
                _utcNow += delta;
                _timestampTicks += delta.Ticks;
                foreach (SteppableTimer timer in _timers)
                {
                    if (!timer.Disposed && timer.DueTicks <= _timestampTicks)
                    {
                        timer.DueTicks = timer.PeriodTicks == Timeout.Infinite ? long.MaxValue : _timestampTicks + timer.PeriodTicks;
                        due.Add(timer);
                    }
                }
            }
            foreach (SteppableTimer timer in due)
                timer.Invoke();
        }

        private void SignalLocked()
        {
            _timerSignal.TrySetResult(true);
            _timerSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private sealed class SteppableTimer : ITimer
        {
            private readonly SteppableTimeProvider _owner;
            private readonly TimerCallback _callback;
            private readonly object? _state;
            public long DueTicks = long.MaxValue;
            public long PeriodTicks = Timeout.Infinite;
            public bool Disposed;

            public SteppableTimer(SteppableTimeProvider owner, TimerCallback callback, object? state)
            {
                _owner = owner;
                _callback = callback;
                _state = state;
            }

            public void SetScheduleLocked(long nowTicks, TimeSpan dueTime, TimeSpan period)
            {
                DueTicks = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : nowTicks + Math.Max(0, dueTime.Ticks);
                PeriodTicks = period == Timeout.InfiniteTimeSpan || period <= TimeSpan.Zero ? Timeout.Infinite : period.Ticks;
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (_owner._lock)
                {
                    if (Disposed) return false;
                    SetScheduleLocked(_owner._timestampTicks, dueTime, period);
                    _owner.SignalLocked();
                    return true;
                }
            }

            public void Invoke()
            {
                lock (_owner._lock)
                {
                    if (Disposed) return;
                }
                _callback(_state);
            }

            public void Dispose()
            {
                lock (_owner._lock)
                {
                    Disposed = true;
                    DueTicks = long.MaxValue;
                    _owner._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class DuplexMemoryStream : Stream
    {
        private readonly AnonymousPipeServerStream _writer;
        private readonly AnonymousPipeClientStream _reader;

        private DuplexMemoryStream(AnonymousPipeServerStream writer, AnonymousPipeClientStream reader)
        {
            _writer = writer;
            _reader = reader;
        }

        public static (DuplexMemoryStream Left, DuplexMemoryStream Right) CreatePair()
        {
            var leftToRight = new AnonymousPipeServerStream(PipeDirection.Out);
            var rightRead = new AnonymousPipeClientStream(PipeDirection.In, leftToRight.GetClientHandleAsString());
            var rightToLeft = new AnonymousPipeServerStream(PipeDirection.Out);
            var leftRead = new AnonymousPipeClientStream(PipeDirection.In, rightToLeft.GetClientHandleAsString());
            return (new DuplexMemoryStream(leftToRight, leftRead), new DuplexMemoryStream(rightToLeft, rightRead));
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
