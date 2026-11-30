# Task

> 143 nodes · cohesion 0.04

## Key Concepts

- **Task** (1078 connections)
- **CancellationToken** (638 connections)
- **IReadOnlyList** (122 connections)
- **NLServiceADB** (44 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **NLServiceADB.RunAsync()** (23 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **AdbDeviceTracker** (20 connections) — `src/LINUX/Control/AdbDeviceTracker.cs`
- **FakeUsbBackend** (13 connections) — `tests/NOVORA.VisionEngine.Exchange.Tests/Program.cs`
- **INLInputOutput.CreateAsync()** (12 connections) — `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- **NLServiceADB.GetDeviceCapabilitiesAsync()** (11 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **NLControlFileTransferV2.WriteSenderAsync()** (10 connections) — `src/LINUX/Files/NLControlFileTransferV2.cs`
- **RecordingOutput** (10 connections) — `src/LINUX/tests/ExInChecks.cs`
- **NLInputDevice** (10 connections) — `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- **LinuxNovoraFolder** (9 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- **LENetworkRelay.ApplyPolicyAsync()** (9 connections) — `src/WINDOWS/LinkEngine/Network/LENetworkRelay.cs`
- **NLServiceADB.QueryConnectedDeviceEntriesAsync()** (9 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **NLServiceADB.ReadDeviceAsync()** (9 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **NLServiceADB.ShellAsync()** (9 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **NLServiceADB.StartServerAsync()** (9 connections) — `src/WINDOWS/Service/NLServiceADB.cs`
- **VEExchangeUsbBackend.PushAsync()** (9 connections) — `src/WINDOWS/VisionEngine/Exchange/VEExchangeUsbBackend.cs`
- **NLServiceADB** (9 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **AdbDeviceTracker.TrackOnceAsync()** (8 connections) — `src/LINUX/Control/AdbDeviceTracker.cs`
- **ILinuxLinkEngine.StartAsync()** (8 connections) — `src/LINUX/Control/ILinuxLinkEngine.cs`
- **NLControlFileTransferV2.ReadReplyAsync()** (8 connections) — `src/LINUX/Files/NLControlFileTransferV2.cs`
- **NLControlFileTransferV2.WriteWireAsync()** (8 connections) — `src/LINUX/Files/NLControlFileTransferV2.cs`
- **LinuxNovoraFolder.PullAsync()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- *... and 118 more nodes in this community*

## Relationships

- [TimeSpan](TimeSpan.md) (84 shared connections)
- [Stream](Stream.md) (75 shared connections)
- [NLServiceADB](NLServiceADB.md) (65 shared connections)
- [VEControlManager](VEControlManager.md) (55 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (49 shared connections)
- [ValueTask](ValueTask.md) (45 shared connections)
- [ExInOutputGeneration](ExInOutputGeneration.md) (45 shared connections)
- [VEExchangeTransfer](VEExchangeTransfer.md) (44 shared connections)
- [VEExchangeResult](VEExchangeResult.md) (42 shared connections)
- [Action](Action.md) (37 shared connections)
- [LETransportManager](LETransportManager.md) (35 shared connections)
- [IAsyncDisposable](IAsyncDisposable.md) (34 shared connections)

## Source Files

- `src/ANDROID/AndroidVideo/NLAndroidControlAccessibilityService.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- `src/LINUX/Control/AdbDeviceTracker.cs`
- `src/LINUX/Control/ILinuxLinkEngine.cs`
- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/Control/LinuxControlHost.cs`
- `src/LINUX/ExInEngine/LinuxExInControl.cs`
- `src/LINUX/Files/NLControlFileTransferV2.cs`
- `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- `src/LINUX/tests/AutoConnectChecks.cs`
- `src/LINUX/tests/ExInChecks.cs`
- `src/LINUX/tests/LinkChecks.cs`
- `src/LINUX/tests/Program.cs`
- `src/WINDOWS/Contracts/Input/NLInputOutput.cs`
- `src/WINDOWS/ExInEngine/ExInOutput.cs`
- `src/WINDOWS/LinkEngine/Network/LENetworkRelay.cs`
- `src/WINDOWS/LinkEngine/Network/LERelayPolicySession.cs`
- `src/WINDOWS/Service/NLServiceADB.cs`
- `src/WINDOWS/Service/NLServiceDeviceFile.cs`

## Audit Trail

- EXTRACTED: 2173 (98%)
- INFERRED: 55 (2%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*