# LinuxAutoConnector.EvaluateUsbAsync

> 19 nodes · cohesion 0.13

## Key Concepts

- **LinuxAutoConnector.EvaluateUsbAsync()** (13 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **UsbAutoDecision** (13 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **UsbAutoState** (9 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **AutoConnectChecks.Expect()** (6 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LinuxAutoConnectPolicy.DecideUsb()** (5 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **UsbAutoPlan** (5 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **LinuxAutoConnector.DeviceName()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **UsbAutoState.UsbAutoState()** (2 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **Idle** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **Restart** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **Start** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **Stop** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitAmbiguous** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitAuthorization** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitBackoff** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitGaveUp** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitLanBusy** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **WaitPaused** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **UsbAutoPlan.UsbAutoPlan()** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`

## Relationships

- [AdbDevice](AdbDevice.md) (7 shared connections)
- [LinuxAutoConnector](LinuxAutoConnector.md) (4 shared connections)
- [Task](Task.md) (4 shared connections)
- [system_text_json](system_text_json.md) (3 shared connections)
- [LinuxAutoConnector.EvaluateLanAsync](LinuxAutoConnector.EvaluateLanAsync.md) (2 shared connections)
- [FakeTarget](FakeTarget.md) (1 shared connections)
- [NLUIWindowMain.QueueAutomaticUsb](NLUIWindowMain.QueueAutomaticUsb.md) (1 shared connections)
- [TimeSpan](TimeSpan.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/tests/AutoConnectChecks.cs`

## Audit Trail

- EXTRACTED: 42 (93%)
- INFERRED: 3 (7%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*