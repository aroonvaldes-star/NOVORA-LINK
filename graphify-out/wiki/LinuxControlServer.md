# LinuxControlServer

> 82 nodes · cohesion 0.05

## Key Concepts

- **LinuxControlServer** (85 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinuxControlServer.HandleRequestAsync()** (25 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinuxControlServer.HandleClientAsync()** (20 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinkChecks.ControlSpeedTestAsync()** (20 connections) — `src/LINUX/tests/LinkChecks.cs`
- **ControlProtocol.cs** (19 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **MobileConnectionChecks.CheckNegotiationAsync()** (19 connections) — `src/LINUX/tests/MobileConnectionChecks.cs`
- **VisionExchangeChecks.ControlActionsAsync()** (17 connections) — `src/LINUX/tests/VisionExchangeChecks.cs`
- **ConnectionSelectionChecks.RunAsync()** (16 connections) — `src/LINUX/tests/ConnectionSelectionChecks.cs`
- **ControlReply** (14 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **ControlProtocol.WriteAsync()** (13 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **LinuxControlServer.DisposeAsync()** (13 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinuxControlServer.CreateSnapshot()** (12 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **ControlRequest** (11 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **LinuxControlServer.Start()** (11 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **ConnectionSelectionChecks.PairAsync()** (11 connections) — `src/LINUX/tests/ConnectionSelectionChecks.cs`
- **ControlSnapshot** (9 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **LinuxControlServer.LinuxControlServer()** (9 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **ConnectionSelectionChecks.ConnectAsync()** (9 connections) — `src/LINUX/tests/ConnectionSelectionChecks.cs`
- **LanLivePairProbe.RunAsync()** (9 connections) — `src/LINUX/tests/LanLivePairProbe.cs`
- **LanLivePairProbe.SendAsync()** (9 connections) — `src/LINUX/tests/LanLivePairProbe.cs`
- **SslStream** (9 connections)
- **LinuxControlServer.WritePushAsync()** (8 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinuxControlServer.WriteSessionReplyAsync()** (8 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **LinuxControlServer.HandleMediaAsync()** (7 connections) — `src/LINUX/Control/LinuxControlServer.cs`
- **ControlRequest.ControlRequest()** (6 connections) — `src/LINUX/Control/ControlProtocol.cs`
- *... and 57 more nodes in this community*

## Relationships

- [Task](Task.md) (22 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (18 shared connections)
- [LinuxTrustStore](LinuxTrustStore.md) (15 shared connections)
- [Stream](Stream.md) (11 shared connections)
- [IPAddress](IPAddress.md) (10 shared connections)
- [system_text_json](system_text_json.md) (7 shared connections)
- [LinuxLinkEngine](LinuxLinkEngine.md) (7 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (6 shared connections)
- [Button](Button.md) (6 shared connections)
- [VisionExchangeChecks.LiveRuntimeAsync](VisionExchangeChecks.LiveRuntimeAsync.md) (5 shared connections)
- [LinuxVisionSettings](LinuxVisionSettings.md) (5 shared connections)
- [ILinuxLinkEngine](ILinuxLinkEngine.md) (5 shared connections)

## Source Files

- `src/LINUX/Control/ControlProtocol.cs`
- `src/LINUX/Control/LinuxControlServer.cs`
- `src/LINUX/Files/LinuxFilesNetwork.cs`
- `src/LINUX/tests/ConnectionSelectionChecks.cs`
- `src/LINUX/tests/LanLivePairProbe.cs`
- `src/LINUX/tests/LinkChecks.cs`
- `src/LINUX/tests/MobileConnectionChecks.cs`
- `src/LINUX/tests/VisionExchangeChecks.cs`

## Audit Trail

- EXTRACTED: 253 (75%)
- INFERRED: 84 (25%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*