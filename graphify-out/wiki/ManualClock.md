# ManualClock

> 7 nodes · cohesion 0.33

## Key Concepts

- **ManualClock** (10 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ManualClock.GetUtcNow()** (3 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ManualClock.GetTimestamp()** (2 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **Timer** (2 connections)
- **ManualClock.cs** (1 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **ManualClock.Advance()** (1 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`
- **TimestampFrequency** (1 connections) — `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`

## Relationships

- [ITimer](ITimer.md) (2 shared connections)
- [List](List.md) (1 shared connections)
- [TimeProvider](TimeProvider.md) (1 shared connections)
- [DateTimeOffset](DateTimeOffset.md) (1 shared connections)
- [NLControlTrustServer](NLControlTrustServer.md) (1 shared connections)

## Source Files

- `tests/NOVORA.NetworkPolicy.Tests/ManualClock.cs`

## Audit Trail

- EXTRACTED: 13 (100%)
- INFERRED: 0 (0%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*