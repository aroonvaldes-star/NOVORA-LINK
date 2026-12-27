# AdbDevice

> 22 nodes · cohesion 0.31

## Key Concepts

- **AdbDevice** (27 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AutoConnectChecks** (17 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckManualControlAndSafetyAsync()** (17 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LinuxAutoConnector.EvaluateOnceAsync()** (13 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **AutoConnectChecks.CheckAuthorizationTimeoutAndSessionEndAsync()** (12 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckBoundedUsbAttemptsAsync()** (12 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.RunAsync()** (12 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.Assert()** (11 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckLanFollowsNetworkAsync()** (11 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckUsbLifecycleAsync()** (11 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckWirelessAdbAsync()** (11 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **ManualTime** (11 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AdbDevice.AdbDevice()** (10 connections) — `src/LINUX/Control/AdbBridge.cs`
- **LinuxAutoConnector.LinuxAutoConnector()** (8 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **AutoConnectChecks.CheckTrackerFramingAsync()** (8 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AdbDeviceTracker.ParseFrame()** (6 connections) — `src/LINUX/Control/AdbDeviceTracker.cs`
- **AutoConnectChecks.CheckLanChoice()** (5 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AutoConnectChecks.CheckUsbPolicy()** (5 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AdbBridge.ParseDevice()** (4 connections) — `src/LINUX/Control/AdbBridge.cs`
- **AutoConnectChecks.CheckRetryDelays()** (4 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **ManualTime.Advance()** (2 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **AdbDevice.ToString()** (1 connections) — `src/LINUX/Control/AdbBridge.cs`

## Relationships

- [Task](Task.md) (20 shared connections)
- [LinuxAutoConnector](LinuxAutoConnector.md) (15 shared connections)
- [FakeTarget](FakeTarget.md) (9 shared connections)
- [LinuxAutoConnector.EvaluateUsbAsync](LinuxAutoConnector.EvaluateUsbAsync.md) (7 shared connections)
- [LinuxAutoConnector.EvaluateLanAsync](LinuxAutoConnector.EvaluateLanAsync.md) (7 shared connections)
- [LinuxLinkEngine](LinuxLinkEngine.md) (4 shared connections)
- [Action](Action.md) (3 shared connections)
- [MainWindow](MainWindow.md) (2 shared connections)
- [Button](Button.md) (2 shared connections)
- [DateTimeOffset](DateTimeOffset.md) (2 shared connections)
- [system_text_json](system_text_json.md) (1 shared connections)
- [TimeProvider](TimeProvider.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/AdbBridge.cs`
- `src/LINUX/Control/AdbDeviceTracker.cs`
- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/tests/AutoConnectChecks.cs`

## Audit Trail

- EXTRACTED: 103 (71%)
- INFERRED: 43 (29%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*