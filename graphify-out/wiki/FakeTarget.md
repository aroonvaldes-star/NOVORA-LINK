# FakeTarget

> 27 nodes · cohesion 0.08

## Key Concepts

- **FakeTarget** (23 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IAutoConnectTarget** (17 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxControlHost.StopLanAsync()** (6 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **IAutoConnectTarget.StopLanAsync()** (5 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **IAutoConnectTarget.StopUsbAsync()** (5 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxControlHost.StopUsbAsync()** (5 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **LinuxAutoConnector.StopUsbAsync()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **FakeTarget.StopLanAsync()** (4 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **FakeTarget.StopUsbAsync()** (4 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IsLanAuthorized** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **IsRunning** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **IsUsbAuthorized** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **IsUsbRunning** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LanAddress** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LanBusy** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **UsbIsWireless** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **UsbSerial** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **IsLanAuthorized** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IsLanAuthorizedValue** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IsRunning** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IsUsbAuthorized** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **IsUsbRunning** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LanAddress** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LanBusy** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LanBusyValue** (1 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- *... and 2 more nodes in this community*

## Relationships

- [Task](Task.md) (11 shared connections)
- [AdbDevice](AdbDevice.md) (9 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (4 shared connections)
- [LinuxAutoConnector](LinuxAutoConnector.md) (2 shared connections)
- [IPAddress](IPAddress.md) (2 shared connections)
- [MainWindow](MainWindow.md) (2 shared connections)
- [system_text_json](system_text_json.md) (1 shared connections)
- [LinuxAutoConnector.EvaluateLanAsync](LinuxAutoConnector.EvaluateLanAsync.md) (1 shared connections)
- [LinuxAutoConnector.EvaluateUsbAsync](LinuxAutoConnector.EvaluateUsbAsync.md) (1 shared connections)
- [LinuxControlServer](LinuxControlServer.md) (1 shared connections)
- [LinuxLinkEngine](LinuxLinkEngine.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/Control/LinuxControlHost.cs`
- `src/LINUX/tests/AutoConnectChecks.cs`

## Audit Trail

- EXTRACTED: 52 (83%)
- INFERRED: 11 (17%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*