# BlockingWriteStream

> 12 nodes · cohesion 0.17

## Key Concepts

- **BlockingWriteStream** (16 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.WriteAsync()** (4 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.Seek()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **CanRead** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **CanSeek** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **CanWrite** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.Flush()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **Length** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **Position** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.Read()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.SetLength()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **BlockingWriteStream.Write()** (1 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`

## Relationships

- [ValueTask](ValueTask.md) (3 shared connections)
- [Action](Action.md) (2 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (1 shared connections)
- [Stream](Stream.md) (1 shared connections)
- [CancelSealDuplex](CancelSealDuplex.md) (1 shared connections)
- [Task](Task.md) (1 shared connections)

## Source Files

- `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`

## Audit Trail

- EXTRACTED: 20 (100%)
- INFERRED: 0 (0%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*