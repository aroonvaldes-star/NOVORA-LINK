# Guid

> 56 nodes · cohesion 0.07

## Key Concepts

- **Guid** (62 connections)
- **NLControlFileLeaseCoordinatorV2** (27 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileTransferLease** (24 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLFileFrameKindV2** (14 connections) — `src/LINUX/Files/NLControlFileProtocolV2.cs`
- **NLFileLease** (13 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLControlFileTransferLease.AcquireAsync()** (10 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLControlFileLeaseCoordinatorV2.AcquireLocalAsync()** (9 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLFileLeaseRequestV2** (9 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileLeaseCoordinatorV2.PollRemote()** (7 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLFileTransferDirectionV2** (7 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLFileLeaseGrantV2** (6 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileTransferLease.CancelBeforeBegin()** (6 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLFileTransferResultV2** (6 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **NLControlFileLeaseCoordinatorV2.NotifyTerminal()** (5 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileLeaseCoordinatorV2.PruneLocked()** (5 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileTransferLease.GrantNext()** (5 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **NLControlFileTransferLease.NotifyTerminal()** (5 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **Request** (5 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- **CancellationTokenRegistration** (4 connections)
- **NLControlFileLeaseCoordinatorV2.CancelLocalBeforeBegin()** (4 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileLeaseCoordinatorV2.CancelRemote()** (4 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileLeaseCoordinatorV2.ConfirmLocalBegin()** (4 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **Remote** (4 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileLeaseCoordinatorV2.ThrowIfClosed()** (4 connections) — `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- **NLControlFileTransferLease.CancelPending()** (4 connections) — `src/LINUX/Files/NLControlFileTransferLease.cs`
- *... and 31 more nodes in this community*

## Relationships

- [NLControlFileTransferV2](NLControlFileTransferV2.md) (30 shared connections)
- [NLControlFileLeaseCoordinatorV2](NLControlFileLeaseCoordinatorV2.md) (18 shared connections)
- [system_io](system_io.md) (9 shared connections)
- [ValueTask](ValueTask.md) (7 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2_2.md) (6 shared connections)
- [Action](Action.md) (6 shared connections)
- [Task](Task.md) (6 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (3 shared connections)
- [IntPtr](IntPtr.md) (2 shared connections)
- [VECoreEngine](VECoreEngine.md) (2 shared connections)
- [ExInSdl](ExInSdl.md) (2 shared connections)
- [Dictionary](Dictionary.md) (2 shared connections)

## Source Files

- `src/LINUX/Files/LinuxVisionFiles.cs`
- `src/LINUX/Files/NLControlFileLeaseCoordinatorV2.cs`
- `src/LINUX/Files/NLControlFileProtocolV2.cs`
- `src/LINUX/Files/NLControlFileTransferLease.cs`
- `src/LINUX/Files/NLControlFileTransferV2.cs`
- `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- `tests/NOVORA.VisionEngine.Exchange.Tests/Program.cs`

## Audit Trail

- EXTRACTED: 187 (91%)
- INFERRED: 18 (9%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*