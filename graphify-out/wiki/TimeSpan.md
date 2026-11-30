# TimeSpan

> 143 nodes · cohesion 0.04

## Key Concepts

- **TimeSpan** (106 connections)
- **SemaphoreSlim** (57 connections)
- **LECoreResult** (36 connections) — `src/WINDOWS/LinkEngine/Core/LECoreResult.cs`
- **LERuntimeManager** (33 connections) — `src/WINDOWS/LinkEngine/Runtime/LERuntimeManager.cs`
- **LECoreEngine** (30 connections) — `src/WINDOWS/LinkEngine/Core/LECoreEngine.cs`
- **LENetworkManager** (29 connections) — `src/WINDOWS/LinkEngine/Network/LENetworkManager.cs`
- **LERecoveryManager** (28 connections) — `src/WINDOWS/LinkEngine/Recovery/LERecoveryManager.cs`
- **LERuntimeManager.StartAsync()** (28 connections) — `src/WINDOWS/LinkEngine/Runtime/LERuntimeManager.cs`
- **LEDeviceManager** (26 connections) — `src/WINDOWS/LinkEngine/Device/LEDeviceManager.cs`
- **LETransportManager.OpenAsync()** (26 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LERecoveryManager.RecoverInfrastructureAsync()** (24 connections) — `src/WINDOWS/LinkEngine/Recovery/LERecoveryManager.cs`
- **LECoreResult.Ok()** (23 connections) — `src/WINDOWS/LinkEngine/Core/LECoreResult.cs`
- **LECoreResult.Fail()** (22 connections) — `src/WINDOWS/LinkEngine/Core/LECoreResult.cs`
- **ConcurrentDictionary** (20 connections)
- **LENetworkManager.StartAsync()** (20 connections) — `src/WINDOWS/LinkEngine/Network/LENetworkManager.cs`
- **LERecoveryManager.RecoverSocketAsync()** (19 connections) — `src/WINDOWS/LinkEngine/Recovery/LERecoveryManager.cs`
- **LESessionMeasurementTests.Run()** (18 connections) — `tests/NOVORA.LinkEngine.Tests/LESessionMeasurementTests.cs`
- **LEDeviceManager.ConnectAsync()** (17 connections) — `src/WINDOWS/LinkEngine/Device/LEDeviceManager.cs`
- **LEMetricsDevice** (17 connections) — `src/WINDOWS/LinkEngine/Metrics/LEMetricsCollector.cs`
- **LEMetricsCollector** (16 connections) — `src/WINDOWS/LinkEngine/Metrics/LEMetricsCollector.cs`
- **LETransportManager.CloseAsync()** (16 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LEMetricsCollector.GetOrCreate()** (15 connections) — `src/WINDOWS/LinkEngine/Metrics/LEMetricsCollector.cs`
- **LECoreEngine.ConnectAsync()** (14 connections) — `src/WINDOWS/LinkEngine/Core/LECoreEngine.cs`
- **LENetworkManager.StopAsync()** (14 connections) — `src/WINDOWS/LinkEngine/Network/LENetworkManager.cs`
- **LETransportManager.GetSessionLE()** (14 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- *... and 118 more nodes in this community*

## Relationships

- [Task](Task.md) (84 shared connections)
- [LETransportManager](LETransportManager.md) (51 shared connections)
- [LERecoveryMonitor](LERecoveryMonitor.md) (30 shared connections)
- [NLServiceADB.ExecuteRawAsync](NLServiceADB.ExecuteRawAsync.md) (18 shared connections)
- [IAsyncDisposable](IAsyncDisposable.md) (17 shared connections)
- [system_io](system_io.md) (12 shared connections)
- [NLServiceADB](NLServiceADB.md) (11 shared connections)
- [LERuntimeSession](LERuntimeSession.md) (10 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (8 shared connections)
- [LEDeviceState](LEDeviceState.md) (8 shared connections)
- [Stream](Stream.md) (7 shared connections)
- [ValueTask](ValueTask.md) (7 shared connections)

## Source Files

- `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- `src/WINDOWS/LinkEngine/Core/LECoreEngine.cs`
- `src/WINDOWS/LinkEngine/Core/LECoreResult.cs`
- `src/WINDOWS/LinkEngine/Device/LEDeviceManager.cs`
- `src/WINDOWS/LinkEngine/Metrics/LEMetricsCollector.cs`
- `src/WINDOWS/LinkEngine/Network/LENetworkManager.cs`
- `src/WINDOWS/LinkEngine/Network/LENetworkSession.cs`
- `src/WINDOWS/LinkEngine/Recovery/LERecoveryManager.cs`
- `src/WINDOWS/LinkEngine/Recovery/LERecoveryMonitor.cs`
- `src/WINDOWS/LinkEngine/Runtime/LERuntimeManager.cs`
- `src/WINDOWS/LinkEngine/Runtime/LERuntimeSession.cs`
- `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- `tests/NOVORA.LinkEngine.Tests/LESessionMeasurementTests.cs`
- `tests/NOVORA.LinkEngine.Tests/Program.cs`

## Audit Trail

- EXTRACTED: 731 (85%)
- INFERRED: 130 (15%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*