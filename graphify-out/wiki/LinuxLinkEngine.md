# LinuxLinkEngine

> 56 nodes · cohesion 0.07

## Key Concepts

- **LinuxLinkEngine** (39 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **AdbBridge** (20 connections) — `src/LINUX/Control/AdbBridge.cs`
- **LinuxControlHost.StartUsbCoreAsync()** (15 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **LinuxLinkEngine.StartAsync()** (15 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **AdbBridge.PrepareUsbReverseMappingsAsync()** (14 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.PrepareUsbControlAsync()** (13 connections) — `src/LINUX/Control/AdbBridge.cs`
- **UsbReverseLease.DisposeAsync()** (11 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.GetDevicesAsync()** (10 connections) — `src/LINUX/Control/AdbBridge.cs`
- **LinuxLinkEngine.HandleControlClientAsync()** (10 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **AdbBridge.ExecuteForDeviceAsync()** (8 connections) — `src/LINUX/Control/AdbBridge.cs`
- **LinuxLinkEngine.SetState()** (8 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **LinuxLinkEngine.StopAsync()** (8 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **AdbBridge.ExecuteAsync()** (7 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.PrepareUsbReversePortsAsync()** (7 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.RemoveMappingIfOwnedAsync()** (7 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.EnsureCommandSucceeded()** (6 connections) — `src/LINUX/Control/AdbBridge.cs`
- **LinuxControlHost.StopUsbCoreAsync()** (6 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **LinuxLinkEngine.AcceptLoopAsync()** (6 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **LinuxLinkEngine.DisposeAsync()** (6 connections) — `src/LINUX/Control/LinuxLinkEngine.cs`
- **UsbReverseLease** (6 connections)
- **UsbReverseLease** (5 connections) — `src/LINUX/Control/AdbBridge.cs`
- **ControlInvitation** (5 connections) — `src/LINUX/Control/ControlProtocol.cs`
- **AdbBridge.cs** (4 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AdbBridge.TryFindMapping()** (4 connections) — `src/LINUX/Control/AdbBridge.cs`
- **TunnelBootstrap** (4 connections) — `src/LINUX/Control/ControlProtocol.cs`
- *... and 31 more nodes in this community*

## Relationships

- [Task](Task.md) (30 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (8 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (8 shared connections)
- [LinuxControlServer](LinuxControlServer.md) (7 shared connections)
- [LinuxLinkRelay](LinuxLinkRelay.md) (7 shared connections)
- [AdbDevice](AdbDevice.md) (4 shared connections)
- [system_text_json](system_text_json.md) (3 shared connections)
- [LinuxLanLinkGateway.ServeAsync](LinuxLanLinkGateway.ServeAsync.md) (3 shared connections)
- [IPAddress](IPAddress.md) (3 shared connections)
- [Button](Button.md) (2 shared connections)
- [ValueTask](ValueTask.md) (2 shared connections)
- [TimeSpan](TimeSpan.md) (2 shared connections)

## Source Files

- `src/LINUX/Control/AdbBridge.cs`
- `src/LINUX/Control/ControlProtocol.cs`
- `src/LINUX/Control/LinuxControlHost.cs`
- `src/LINUX/Control/LinuxLinkEngine.cs`
- `src/LINUX/Control/LinuxLinkRelay.cs`
- `src/LINUX/VisionEngine/LinuxVisionEngine.cs`

## Audit Trail

- EXTRACTED: 159 (81%)
- INFERRED: 38 (19%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*