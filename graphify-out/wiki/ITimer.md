# ITimer

> 28 nodes · cohesion 0.12

## Key Concepts

- **ITimer** (10 connections)
- **ControlledTimer** (10 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **Timer** (10 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ManualTimer** (9 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **ControlledTime** (7 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ControlledTime.CreateTimer()** (7 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ManualTime.CreateTimer()** (7 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **ManualClock.CreateTimer()** (7 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **TimerCallback** (6 connections)
- **NLControlTrustServer.CancelInvitation()** (4 connections) — `src/WINDOWS/Control/NLControlTrustServer.cs`
- **ControlledTime.TickAsync()** (4 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **Timer.Change()** (4 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **Timer.DisposeAsync()** (4 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ControlledTimer.Change()** (3 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ControlledTimer.DisposeAsync()** (3 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ManualTimer.Change()** (3 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **ManualTimer.DisposeAsync()** (3 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **ControlledTimer.ControlledTimer()** (2 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ControlledTimer.Dispose()** (2 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ControlledTimer.Fire()** (2 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **ManualTimer.Dispose()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **ManualTimer.ManualTimer()** (2 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **Timer.Dispose()** (2 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **Timer.Timer()** (2 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ChannelWriter** (1 connections)
- *... and 3 more nodes in this community*

## Relationships

- [TimeSpan](TimeSpan.md) (7 shared connections)
- [ValueTask](ValueTask.md) (3 shared connections)
- [Guid](Guid.md) (2 shared connections)
- [NLControlFileLeaseCoordinatorV2](NLControlFileLeaseCoordinatorV2.md) (2 shared connections)
- [NLControlTrustServer](NLControlTrustServer.md) (2 shared connections)
- [Action](Action.md) (2 shared connections)
- [ManualClock](ManualClock.md) (2 shared connections)
- [Stream](Stream.md) (1 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (1 shared connections)
- [TimeProvider](TimeProvider.md) (1 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (1 shared connections)
- [Task](Task.md) (1 shared connections)

## Source Files

- `src/WINDOWS/Control/NLControlTrustServer.cs`
- `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`

## Audit Trail

- EXTRACTED: 66 (90%)
- INFERRED: 7 (10%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*