# Action

> 59 nodes · cohesion 0.13

## Key Concepts

- **Action** (61 connections)
- **NLControlFileTransferV2.SendAsync()** (46 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **MemoryStorage** (30 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **NLControlFileTransferV2.StartAsync()** (27 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **ManualTime** (26 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **TcpPair.CreateAsync()** (23 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **TransferTests** (21 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **NLControlFileProtocolV2.WriteAsync()** (17 connections) — `src/WINDOWS/Control/NLControlFileProtocolV2.cs`
- **TransferTests.DeadlinesAndPauseWatchdog()** (17 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **TransferTests.RunAsync()** (16 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **DeadlineTests.LivePauseStillHasMaximumDuration()** (15 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **ManualTime.Advance()** (15 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **DeadlineTests.BulkBudgetPauseHasBoundedGracefulCancellation()** (14 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **DeadlineTests.CancelledReplyHasIndependentDeadline()** (14 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **DeadlineTests** (12 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **DeadlineTests.ChangedSourcesAndLateAckFailClosed()** (12 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **NLControlFileProtocolV2.Ack()** (11 connections) — `src/WINDOWS/Control/NLControlFileProtocolV2.cs`
- **DeadlineTests.BlockedNetworkWriteHasDeadline()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **TransferTests.LeaseFifoAndTerminalOwnership()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **TransferTests.PendingSafSixtySecondPause()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **TransferTests.ReceiverEnforcesCreditAndOffsets()** (11 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- **CompletionRaceTests.RunAsync()** (10 connections) — `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- **DeadlineTests.CompleteMustMatchHashAndLength()** (10 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **DeadlineTests.MustFail()** (10 connections) — `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- **TransferTests.ExpectFailure()** (10 connections) — `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`
- *... and 34 more nodes in this community*

## Relationships

- [Task](Task.md) (37 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2_2.md) (31 shared connections)
- [NLControlFileLeaseCoordinatorV2](NLControlFileLeaseCoordinatorV2.md) (25 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (22 shared connections)
- [Stream](Stream.md) (8 shared connections)
- [NLAndroidUIActivity](NLAndroidUIActivity.md) (7 shared connections)
- [Guid](Guid.md) (6 shared connections)
- [ValueTask](ValueTask.md) (6 shared connections)
- [CancelSealDuplex](CancelSealDuplex.md) (6 shared connections)
- [DeadlineFlushGateStream](DeadlineFlushGateStream.md) (4 shared connections)
- [TimeSpan](TimeSpan.md) (4 shared connections)
- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (3 shared connections)

## Source Files

- `src/WINDOWS/Control/NLControlFileProtocolV2.cs`
- `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- `tests/NOVORA.FileProtocol.Tests/CompletionRaceTests.cs`
- `tests/NOVORA.FileProtocol.Tests/DeadlineTests.cs`
- `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- `tests/NOVORA.FileProtocol.Tests/TransferTests.cs`

## Audit Trail

- EXTRACTED: 321 (76%)
- INFERRED: 101 (24%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*