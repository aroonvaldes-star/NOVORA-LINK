# LETransportManager

> 70 nodes · cohesion 0.06

## Key Concepts

- **LETransportManager** (59 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **TcpClient** (37 connections)
- **LETransportManager.HandleClientLEAsync()** (16 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportListener** (14 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportListener.cs`
- **LETransportManager.RunPersistentSessionLEAsync()** (13 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.StopListenerLEAsync()** (11 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportHandshake** (10 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportHandshake.cs`
- **LETransportManager.CloseInternalLEAsync()** (10 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.InjectClientDisconnectLEAsync()** (10 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportPort** (10 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportPort.cs`
- **Pair** (9 connections) — `src/LINUX/tests/VisionExchangeChecks.cs`
- **Pair** (9 connections) — `src/LINUX/tests/VisionRuntimeChecks.cs`
- **LETransportManager.AcceptLoopLEAsync()** (9 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.DisposeAsync()** (9 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.FailAndCleanupLEAsync()** (8 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.UpdateSessionLE()** (8 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportHandshake.ReadFrameLEAsync()** (7 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportHandshake.cs`
- **LETransportHandshake.WriteFrameLEAsync()** (7 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportHandshake.cs`
- **LETransportManager.CleanupReverseLEAsync()** (7 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.PublishSessionChangedLE()** (7 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.StopAcceptLoopLEAsync()** (7 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportHandshake.ReadExactlyLEAsync()** (6 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportHandshake.cs`
- **LETransportListener.AcceptTcpClientAsync()** (6 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportListener.cs`
- **LETransportManager.CreateHandshakeWaiterLE()** (6 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- **LETransportManager.MarkClientDisconnectedLE()** (6 connections) — `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- *... and 45 more nodes in this community*

## Relationships

- [TimeSpan](TimeSpan.md) (51 shared connections)
- [Task](Task.md) (35 shared connections)
- [Stream](Stream.md) (17 shared connections)
- [LERecoveryMonitor](LERecoveryMonitor.md) (8 shared connections)
- [system_io](system_io.md) (5 shared connections)
- [ValueTask](ValueTask.md) (4 shared connections)
- [IPAddress](IPAddress.md) (4 shared connections)
- [IDisposable](IDisposable.md) (3 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (3 shared connections)
- [NLAndroidVpnService](NLAndroidVpnService.md) (2 shared connections)
- [NLControlTrustServer](NLControlTrustServer.md) (2 shared connections)
- [LETransportHandshake.TryParseHelloLE](LETransportHandshake.TryParseHelloLE.md) (2 shared connections)

## Source Files

- `src/ANDROID/AndroidVpn/NLAndroidVpnService.cs`
- `src/LINUX/tests/VisionExchangeChecks.cs`
- `src/LINUX/tests/VisionRuntimeChecks.cs`
- `src/WINDOWS/Control/NLControlTrustServer.cs`
- `src/WINDOWS/LinkEngine/Protocol/LEProtocolHeartbeat.cs`
- `src/WINDOWS/LinkEngine/Transport/LETransportHandshake.cs`
- `src/WINDOWS/LinkEngine/Transport/LETransportListener.cs`
- `src/WINDOWS/LinkEngine/Transport/LETransportManager.cs`
- `src/WINDOWS/LinkEngine/Transport/LETransportPort.cs`

## Audit Trail

- EXTRACTED: 275 (94%)
- INFERRED: 18 (6%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*