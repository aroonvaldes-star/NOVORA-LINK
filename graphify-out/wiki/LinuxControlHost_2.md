# LinuxControlHost

> God node · 91 connections · `src/LINUX/Control/LinuxControlHost.cs`

**Community:** [LinuxControlHost](LinuxControlHost.md)

## Connections by Relation

### calls
- ConnectionSelectionChecks.RunAsync() `INFERRED`
- VisionSettingsChecks.Run() `INFERRED`

### contains
- LinuxControlHost.cs `EXTRACTED`

### defines
- SelectedTransport `EXTRACTED`
- IsAuthorized `EXTRACTED`
- Invitation `EXTRACTED`
- UsbSerial `EXTRACTED`
- ExIn `EXTRACTED`
- LanPeerAddress `EXTRACTED`
- LinkMeasurements `EXTRACTED`
- CurrentLinkEngine `EXTRACTED`
- LinkState `EXTRACTED`
- LinkMessage `EXTRACTED`
- ActiveLinkEngine `EXTRACTED`
- VisionServer `EXTRACTED`
- VisionRequested `EXTRACTED`
- VisionRunning `EXTRACTED`
- HasVisionSession `EXTRACTED`
- VisionSettings `EXTRACTED`
- VisionState `EXTRACTED`
- VisionMessage `EXTRACTED`
- VisionTelemetry `EXTRACTED`
- TrustedDevices `EXTRACTED`
- *…and 13 more `defines` connection(s) not listed (lowest-degree first to go)*

### implements
- IAsyncDisposable `EXTRACTED`
- IAutoConnectTarget `EXTRACTED`

### method
- LinuxControlHost.StartLanCore() `EXTRACTED`
- LinuxControlHost.StartUsbCoreAsync() `EXTRACTED`
- LinuxControlHost.DisposeAsync() `EXTRACTED`
- LinuxControlHost.ConfigureVisionSettings() `EXTRACTED`
- LinuxControlHost.GetAdbDevicesAsync() `EXTRACTED`
- LinuxControlHost.StartUsbAsync() `EXTRACTED`
- LinuxControlHost.StartAutomaticConnection() `EXTRACTED`
- LinuxControlHost.StartLanAsync() `EXTRACTED`
- LinuxControlHost.StopUsbCoreAsync() `EXTRACTED`
- LinuxControlHost.StopLanAsync() `EXTRACTED`
- LinuxControlHost.StopLanCoreAsync() `EXTRACTED`
- LinuxControlHost.EnsureTrustStore() `EXTRACTED`
- LinuxControlHost.GetLanAddresses() `EXTRACTED`
- LinuxControlHost.StopUsbAsync() `EXTRACTED`
- LinuxControlHost.GetLanCandidates() `EXTRACTED`
- LinuxControlHost.LinuxControlHost() `EXTRACTED`
- LinuxControlHost.Start() `EXTRACTED`
- LinuxControlHost.RevokeAsync() `EXTRACTED`
- LinuxControlHost.StopVisionAsync() `EXTRACTED`
- LinuxControlHost.RenewInvitation() `EXTRACTED`
- *…and 11 more `method` connection(s) not listed (lowest-degree first to go)*

### references
- [MainWindow](MainWindow_2.md) `EXTRACTED`
- IReadOnlyList `EXTRACTED`
- LinuxControlServer `EXTRACTED`
- SemaphoreSlim `EXTRACTED`
- LinuxVisionRuntime `EXTRACTED`
- LinuxVisionSettings `EXTRACTED`
- LinuxAutoConnector `EXTRACTED`
- IPAddress `EXTRACTED`
- LinuxLinkEngine `EXTRACTED`
- LinuxTrustStore `EXTRACTED`
- LinuxLanLinkEngine `EXTRACTED`
- ILinuxLinkEngine `EXTRACTED`
- LinuxLinkMeasurements `EXTRACTED`
- AdbBridge `EXTRACTED`
- AdbDeviceTracker `EXTRACTED`
- LinuxLanDiscovery `EXTRACTED`
- ILinuxExInControl `EXTRACTED`
- LinuxVisionTelemetry `EXTRACTED`
- UsbReverseLease `EXTRACTED`
- LanInvitation `EXTRACTED`
- *…and 2 more `references` connection(s) not listed (lowest-degree first to go)*

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*