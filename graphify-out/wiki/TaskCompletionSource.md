# TaskCompletionSource

> 36 nodes · cohesion 0.11

## Key Concepts

- **TaskCompletionSource** (45 connections)
- **CancelReadBoundary** (19 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealStorage** (16 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.CancelDuringSealAsync()** (14 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.StalledSealHasCleanupDeadlineAsync()** (13 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.CommitFromPeerAsync()** (12 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests** (11 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.CancelBeforeClaimAsync()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.FailedSealAsync()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **NLControlFileTransferV2.DisposeAsync()** (10 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **CancelSealRaceTests.CloseDuringSealAsync()** (10 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.ReadTerminalAsync()** (8 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.RunAsync()** (8 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **SealBoundary** (7 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealDuplex.CreatePair()** (6 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealRaceTests.RequireAckAsync()** (6 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealStorage.CancelSealStorage()** (6 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelReadBoundary.WriteAsync()** (4 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **Target** (2 connections)
- **CancelReadBoundary.CancelReadBoundary()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelSealStorage.Signal()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CanRead** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CanSeek** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CanWrite** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **CancelReadBoundary.Dispose()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- *... and 11 more nodes in this community*

## Relationships

- [Action](Action.md) (22 shared connections)
- [Task](Task.md) (12 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2_2.md) (9 shared connections)
- [ValueTask](ValueTask.md) (6 shared connections)
- [NLAndroidControlAccessibilityService](NLAndroidControlAccessibilityService.md) (6 shared connections)
- [IAsyncDisposable](IAsyncDisposable.md) (4 shared connections)
- [Stream](Stream.md) (4 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (4 shared connections)
- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (3 shared connections)
- [NLControlFileLeaseCoordinatorV2](NLControlFileLeaseCoordinatorV2.md) (3 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (3 shared connections)
- [CancelSealDuplex](CancelSealDuplex.md) (3 shared connections)

## Source Files

- `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`

## Audit Trail

- EXTRACTED: 155 (91%)
- INFERRED: 15 (9%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*