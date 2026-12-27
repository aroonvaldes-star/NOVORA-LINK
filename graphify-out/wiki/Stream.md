# Stream

> 80 nodes · cohesion 0.06

## Key Concepts

- **Stream** (120 connections)
- **LESpeedTestServer** (25 connections) — `src/WINDOWS/LinkEngine/Metrics/LESpeedTestServer.cs`
- **NLAndroidVpnService.RunAsync()** (24 connections) — `src/ANDROID/AndroidVpn/NLAndroidVpnService.cs`
- **NLControlLanDataGateway** (24 connections) — `src/WINDOWS/Control/NLControlLanDataGateway.cs`
- **NLControlProtocol.ReadAsync()** (21 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/Control/NLControlProtocol.cs`
- **NLControlProtocol.WriteAsync()** (21 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/Control/NLControlProtocol.cs`
- **LinkEngineTransportDataTests.TestMalformedDataTokenDoesNotStopGatewayAsync()** (17 connections) — `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- **NLControlInputResponse** (15 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/Control/NLControlProtocol.cs`
- **ControlProtocol.ReadAsync()** (15 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **NLControlTrustServer.ServeAsync()** (15 connections) — `src/WINDOWS/Control/NLControlTrustServer.cs`
- **NLControlVpnProtocol.IsValidSessionToken()** (15 connections) — `src/WINDOWS/Control/NLControlVpnProtocol.cs`
- **LinkEngineTransportDataTests.TestMalformedDataTokenDoesNotStopGatewayAsync()** (15 connections) — `tests/NOVORA.LinkEngine.Tests/Program.cs`
- **NLAndroidVideoService.RunControlAsync()** (14 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`
- **NLControlInputLoop.RunDuplexAsync()** (14 connections) — `src/WINDOWS/Control/NLControlInputLoop.cs`
- **NLAndroidLanFileReceiver.RunAsync()** (13 connections) — `src/ANDROID/AndroidStorage/NLAndroidLanFileReceiver.cs`
- **NLControlVpnProtocol** (13 connections) — `src/WINDOWS/Control/NLControlVpnProtocol.cs`
- **LinkEngineTransportDataTests.TestLanGatewaySurvivesSlowTlsAsync()** (12 connections) — `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- **NLAndroidServiceVeLanCapture.MonitorControlAsync()** (12 connections) — `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- **NLAndroidVpnService.ConnectLanAsync()** (11 connections) — `src/ANDROID/AndroidVpn/NLAndroidVpnService.cs`
- **LinuxVisionLanChannel.AcceptAsync()** (11 connections) — `src/LINUX/VisionEngine/LinuxVisionLanChannel.cs`
- **NLControlLanDataGateway.ServeAsync()** (11 connections) — `src/WINDOWS/Control/NLControlLanDataGateway.cs`
- **LESpeedTestServer.HandleAsync()** (11 connections) — `src/WINDOWS/LinkEngine/Metrics/LESpeedTestServer.cs`
- **JsonSerializerOptions** (10 connections)
- **NLControlLinkOffer** (10 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/Control/NLControlProtocol.cs`
- **VETransportLanChannel.AcceptAsync()** (10 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportLanChannel.cs`
- *... and 55 more nodes in this community*

## Relationships

- [Task](Task.md) (75 shared connections)
- [LETransportManager](LETransportManager.md) (17 shared connections)
- [LinkEngineTransportDataTests](LinkEngineTransportDataTests.md) (16 shared connections)
- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (15 shared connections)
- [NLAndroidVpnService](NLAndroidVpnService.md) (14 shared connections)
- [LinkEngineTransportDataTests](LinkEngineTransportDataTests_2.md) (14 shared connections)
- [NLControlTrustStore](NLControlTrustStore.md) (12 shared connections)
- [LinuxControlServer](LinuxControlServer.md) (11 shared connections)
- [NLAndroidControlAccessibilityService](NLAndroidControlAccessibilityService.md) (10 shared connections)
- [VEControlManager](VEControlManager.md) (10 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (9 shared connections)
- [NLControlVeLanOffer](NLControlVeLanOffer.md) (9 shared connections)

## Source Files

- `PES_STM/streaming-backup/src/LINK Control/AndroidService/NLAndroidServiceControl.cs`
- `PES_STM/streaming-backup/src/NOVORA LINK/Control/NLControlProtocol.cs`
- `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- `PES_STM/tests/NOVORA.LinkEngine.Tests/LEEgressTests.cs`
- `src/ANDROID/AndroidService/NLAndroidServiceControl.cs`
- `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- `src/ANDROID/AndroidStorage/NLAndroidLanFileReceiver.cs`
- `src/ANDROID/AndroidVideo/NLAndroidAudioCapture.cs`
- `src/ANDROID/AndroidVideo/NLAndroidControlAccessibilityService.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`
- `src/ANDROID/AndroidVpn/NLAndroidVpnService.cs`
- `src/LINUX/Control/ControlProtocol.cs`
- `src/LINUX/VisionEngine/LinuxVisionLanChannel.cs`
- `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- `src/WINDOWS/Control/NLControlInputLoop.cs`
- `src/WINDOWS/Control/NLControlLanDataGateway.cs`
- `src/WINDOWS/Control/NLControlProtocol.cs`
- `src/WINDOWS/Control/NLControlTrustServer.cs`
- `src/WINDOWS/Control/NLControlVpnProtocol.cs`

## Audit Trail

- EXTRACTED: 518 (89%)
- INFERRED: 63 (11%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*