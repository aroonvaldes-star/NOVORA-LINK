# CancelSealDuplex

> 62 nodes · cohesion 0.03

## Key Concepts

- **CancelSealDuplex** (19 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CompletePayloadGateStream** (19 connections) — `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- **TrackingDuplexStream** (18 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **FragmentedReadStream** (15 connections) — `tests/NOVORA.FileProtocol.Tests/Program.cs`
- **SeekOrigin** (12 connections)
- **CancelSealDuplex.WriteAsync()** (4 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CompletePayloadGateStream.WriteAsync()** (4 connections) — `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- **TrackingDuplexStream.WriteAsync()** (4 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **DuplexCommands.Seek()** (2 connections) — `tests/NOVORA.CapturePolicy.Tests/Program.cs`
- **AckDelayStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/Benchmark/Program.cs`
- **CancelReadBoundary.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealDuplex.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CompletePayloadGateStream.CompletePayloadGateStream()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- **CompletePayloadGateStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- **NOVORA.FileProtocol.Tests/Program.cs** (2 connections) — `tests/NOVORA.FileProtocol.Tests/Program.cs`
- **FragmentedReadStream.FragmentedReadStream()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/Program.cs`
- **FragmentedReadStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/Program.cs`
- **TrackingDuplexStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **TrackingDuplexStream.TrackingDuplexStream()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **DeadlineFlushGateStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **BlockingWriteStream.Seek()** (2 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **InputStream.Seek()** (2 connections) — `tests/NOVORA.VisionEngine.Optimization.Tests/Program.cs`
- **CancelSealDuplex.CancelSealDuplex()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CanRead** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CanSeek** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- *... and 37 more nodes in this community*

## Relationships

- [ValueTask](ValueTask.md) (11 shared connections)
- [Task](Task.md) (6 shared connections)
- [Action](Action.md) (6 shared connections)
- [Stream](Stream.md) (4 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (3 shared connections)
- [AckDelayStream](AckDelayStream.md) (2 shared connections)
- [NOVORA.Control](NOVORA.Control.md) (2 shared connections)
- [BlockingWriteStream](BlockingWriteStream_2.md) (1 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (1 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (1 shared connections)
- [system_text_json](system_text_json.md) (1 shared connections)
- [DeadlineFlushGateStream](DeadlineFlushGateStream.md) (1 shared connections)

## Source Files

- `tests/NOVORA.CapturePolicy.Tests/Program.cs`
- `tests/NOVORA.FileProtocol.Tests/Benchmark/Program.cs`
- `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- `tests/NOVORA.FileProtocol.Tests/Program.cs`
- `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- `tests/NOVORA.VisionEngine.Optimization.Tests/Program.cs`

## Audit Trail

- EXTRACTED: 98 (96%)
- INFERRED: 4 (4%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*