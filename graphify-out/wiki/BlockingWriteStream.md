# BlockingWriteStream

> 21 nodes · cohesion 0.09

## Key Concepts

- **BlockingWriteStream** (20 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **ExInHidOutput** (7 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **BlockingWriteStream.WriteAsync()** (4 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **ExInHidOutput.DisposeAsync()** (2 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ExInHidOutput.ExInHidOutput()** (1 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ExInHidOutput.Fail()** (1 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **IsReady** (1 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **Serial** (1 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **BlockingWriteStream.BlockingWriteStream()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **CanRead** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **CanSeek** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **CanWrite** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **BlockingWriteStream.Dispose()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **Entered** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **BlockingWriteStream.Flush()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **Length** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **Position** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **BlockingWriteStream.Read()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **Release** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **BlockingWriteStream.SetLength()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`
- **BlockingWriteStream.Write()** (1 connections) — `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`

## Relationships

- [ValueTask](ValueTask.md) (4 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (2 shared connections)
- [Task](Task.md) (2 shared connections)
- [IAsyncDisposable](IAsyncDisposable.md) (1 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (1 shared connections)
- [Stream](Stream.md) (1 shared connections)
- [CancelSealDuplex](CancelSealDuplex.md) (1 shared connections)

## Source Files

- `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- `tests/NOVORA.NetworkControlProbe.Tests/Program.cs`

## Audit Trail

- EXTRACTED: 31 (100%)
- INFERRED: 0 (0%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*