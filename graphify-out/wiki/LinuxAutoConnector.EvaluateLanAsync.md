# LinuxAutoConnector.EvaluateLanAsync

> 10 nodes · cohesion 0.27

## Key Concepts

- **LinuxAutoConnector.EvaluateLanAsync()** (9 connections) — `src/LINUX/Control/LinuxAutoConnector.cs`
- **LanCandidate** (8 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **LinuxAutoConnectPolicy.ChooseLan()** (7 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **LinuxAutoConnectPolicy** (6 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **LinuxAutoConnectPolicy.RetryDelay()** (6 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **AutoConnectChecks.Lan()** (6 connections) — `src/LINUX/tests/AutoConnectChecks.cs`
- **LinuxControlHost.GetLanCandidates()** (4 connections) — `src/LINUX/Control/LinuxControlHost.cs`
- **NetworkInterfaceType** (2 connections)
- **LinuxAutoConnectPolicy.IsVirtualInterface()** (2 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- **LanCandidate.LanCandidate()** (1 connections) — `src/LINUX/Control/LinuxAutoConnectPolicy.cs`

## Relationships

- [AdbDevice](AdbDevice.md) (7 shared connections)
- [Task](Task.md) (6 shared connections)
- [LinuxAutoConnector](LinuxAutoConnector.md) (3 shared connections)
- [IPAddress](IPAddress.md) (2 shared connections)
- [system_text_json](system_text_json.md) (2 shared connections)
- [TimeSpan](TimeSpan.md) (2 shared connections)
- [LinuxAutoConnector.EvaluateUsbAsync](LinuxAutoConnector.EvaluateUsbAsync.md) (2 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (2 shared connections)
- [FakeTarget](FakeTarget.md) (1 shared connections)

## Source Files

- `src/LINUX/Control/LinuxAutoConnectPolicy.cs`
- `src/LINUX/Control/LinuxAutoConnector.cs`
- `src/LINUX/Control/LinuxControlHost.cs`
- `src/LINUX/tests/AutoConnectChecks.cs`

## Audit Trail

- EXTRACTED: 37 (95%)
- INFERRED: 2 (5%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*