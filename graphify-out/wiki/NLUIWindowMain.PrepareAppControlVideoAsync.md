# NLUIWindowMain.PrepareAppControlVideoAsync

> 45 nodes · cohesion 0.09

## Key Concepts

- **NLUIWindowMain.PrepareAppControlVideoAsync()** (24 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- **NLUIWindowMain.PrepareVeLanVideoAsync()** (23 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoLan.cs`
- **VETransportAppControl** (22 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- **NLUIWindowMain.AcceptVeLanVideoAsync()** (17 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoLan.cs`
- **VETransportLanSession** (16 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportLanSession.cs`
- **NLUIWindowMain.AcceptAppControlVideoAsync()** (13 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- **NLUIWindowMain.DisposeVeLanTransportAsync()** (10 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoLan.cs`
- **VETransportAppControl.AcceptAsync()** (10 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- **LinkEngineTransportDataTests.TestVeInvalidTokenDoesNotInvalidateOfferAsync()** (9 connections) — `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- **NLUIWindowMain.BindLanExchangeVEAsync()** (9 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- **LinkEngineTransportDataTests.TestVeInvalidTokenDoesNotInvalidateOfferAsync()** (9 connections) — `tests/NOVORA.LinkEngine.Tests/Program.cs`
- **NLUIWindowMain.BindUsbExchangeVEAsync()** (8 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- **VETransportAppControl.DisposeAsync()** (8 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- **VETransportAppControlOffer** (8 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- **NLUIWindowMain.DisposeAppControlVideoTransportAsync()** (7 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- **NLUIWindowMain.ExperimentalPeer()** (7 connections) — `src/WINDOWS/UI/NLUIWindowMainExperimentalNetwork.cs`
- **VETransportAppControl.PrepareVE()** (7 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- **NLUIWindowMain.SetVeLanPhase()** (6 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoLan.cs`
- **NLUIWindowMain.ConfigureAppControlReverseAsync()** (6 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- **NLUIWindowMain.ReleaseExchangeVEAsync()** (6 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- **NLUIWindowMain.CompleteAppControlVideoStartVE()** (5 connections) — `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- **NLUIWindowMain.ClearExternalVisionWaitingForDeviceVE()** (5 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionEngine.cs`
- **NLUIWindowMain.EnsureExchangeBinderVE()** (5 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- **NLUIWindowMain.ExchangeCapabilitiesVE()** (5 connections) — `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- **VETransportAppControl.VETransportAppControl()** (5 connections) — `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- *... and 20 more nodes in this community*

## Relationships

- [NLUIWindowMain](NLUIWindowMain.md) (27 shared connections)
- [Task](Task.md) (19 shared connections)
- [NLUIWindowMain.AndroidEngineStateChanged](NLUIWindowMain.AndroidEngineStateChanged.md) (12 shared connections)
- [NLControlReply](NLControlReply.md) (7 shared connections)
- [NLControlVeLanOffer](NLControlVeLanOffer.md) (6 shared connections)
- [IAsyncDisposable](IAsyncDisposable.md) (5 shared connections)
- [VECoreEngine](VECoreEngine.md) (4 shared connections)
- [LinkEngineTransportDataTests](LinkEngineTransportDataTests.md) (3 shared connections)
- [NOVORA LINK/Control/NLControlProtocol.cs](NOVORA_LINK-Control-NLControlProtocol.cs.md) (3 shared connections)
- [CancellationTokenSource](CancellationTokenSource.md) (3 shared connections)
- [VEExchangeLanFileSender](VEExchangeLanFileSender.md) (3 shared connections)
- [NLUIWindowMain.IsVisionEngineRunningVE](NLUIWindowMain.IsVisionEngineRunningVE.md) (3 shared connections)

## Source Files

- `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- `src/WINDOWS/Control/NLControlProtocol.cs`
- `src/WINDOWS/UI/NLUIWindowMainAndroidEngines.cs`
- `src/WINDOWS/UI/NLUIWindowMainAndroidVideoLan.cs`
- `src/WINDOWS/UI/NLUIWindowMainAndroidVideoSource.cs`
- `src/WINDOWS/UI/NLUIWindowMainExperimentalFiles.cs`
- `src/WINDOWS/UI/NLUIWindowMainExperimentalNetwork.cs`
- `src/WINDOWS/UI/NLUIWindowMainVisionEngine.cs`
- `src/WINDOWS/UI/NLUIWindowMainVisionExchange.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeUsbBackend.cs`
- `src/WINDOWS/VisionEngine/Transport/VETransportAppControl.cs`
- `src/WINDOWS/VisionEngine/Transport/VETransportLanSession.cs`
- `tests/NOVORA.LinkEngine.Tests/Program.cs`

## Audit Trail

- EXTRACTED: 147 (67%)
- INFERRED: 72 (33%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*