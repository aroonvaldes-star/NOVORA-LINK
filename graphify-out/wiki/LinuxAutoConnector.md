# LinuxAutoConnector

> 20 nodes · cohesion 0.15

## Key Concepts

- **LinuxAutoConnector** (45 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.Signal()** (8 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxControlHost.StartAutomaticConnection()** (7 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **LinuxAutoConnector.PauseLan()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.PauseUsb()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.PreferUsb()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.Report()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.RunAsync()** (4 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.OnNetworkAvailabilityChanged()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.OnNetworkChanged()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.Report()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.ReportLan()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.ReportUsb()** (3 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **AdbDeviceTracker.Start()** (2 connections) — `src/LINUX/Control/AdbDeviceTracker.cs`
- **LinuxAutoConnector.Start()** (2 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LinuxAutoConnector.UpdateSummary()** (2 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **NetworkAvailabilityEventArgs** (1 connections)
- **LanPaused** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **Summary** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **UsbAttempts** (1 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`

## Relationships

- [AdbDevice](AdbDevice.md) (15 shared connections)
- [Task](Task.md) (5 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (4 shared connections)
- [LinuxAutoConnector.EvaluateUsbAsync](LinuxAutoConnector.EvaluateUsbAsync.md) (4 shared connections)
- [MainWindow](MainWindow.md) (4 shared connections)
- [TimeSpan](TimeSpan.md) (3 shared connections)
- [LinuxAutoConnector.EvaluateLanAsync](LinuxAutoConnector.EvaluateLanAsync.md) (3 shared connections)
- [FakeTarget](FakeTarget.md) (2 shared connections)
- [NLAndroidUIActivity](NLAndroidUIActivity.md) (1 shared connections)
- [DateTimeOffset](DateTimeOffset.md) (1 shared connections)
- [CancellationTokenSource](CancellationTokenSource.md) (1 shared connections)
- [TimeProvider](TimeProvider.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/AdbDeviceTracker.cs`
- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/Control/LinuxControlHost.cs`

## Audit Trail

- EXTRACTED: 57 (75%)
- INFERRED: 19 (25%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*