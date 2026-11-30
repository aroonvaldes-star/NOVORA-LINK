# NLServiceADB

> 60 nodes · cohesion 0.07

## Key Concepts

- **NLServiceADB** (45 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInControlSession** (30 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **ExInHidOutput** (27 connections) — `src/WINDOWS/Integration/ExInHidOutput.cs`
- **NLServiceADB.GetDevicesAsync()** (17 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **NLServiceADB.RunAsync()** (13 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **NLServiceADB.StartServerAsync()** (13 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInControlSession.StartInternalAsync()** (12 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **ExInControlSession.StopAsync()** (12 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **ExInConnectionSupervisor** (11 connections) — `src/WINDOWS/Integration/ExInConnectionSupervisor.cs`
- **ExInCoreEngine** (11 connections) — `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`
- **NLServiceADB.GetWirelessDebuggingEndpointsAsync()** (10 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInDeviceProbe.RunAsync()** (10 connections) — `src/LINUX/tests/ExInDeviceProbe.cs`
- **ExInControlSession.StartAsync()** (10 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **ExInHidOutput.CreateAsync()** (10 connections) — `src/WINDOWS/Integration/ExInHidOutput.cs`
- **ExInCoreEngine.DetachOutputAsync()** (9 connections) — `src/WINDOWS/ExInEngine/ExInCoreEngine.cs`
- **NLServiceADB.ConnectWirelessDebuggingAsync()** (8 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInControlSession.StopInternalAsync()** (8 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **NLServiceConsoleCommand.ExecuteAsync()** (8 connections) — `src/WINDOWS/Service/NLServiceConsoleCommand.cs`
- **NLServiceADB.TryConnectLanEndpointAsync()** (7 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInControlSession.EnsureConnectedAsync()** (7 connections) — `src/WINDOWS/Integration/ExInControlSession.cs`
- **ExInHidOutput.SendAsync()** (7 connections) — `src/WINDOWS/Integration/ExInHidOutput.cs`
- **NLServiceConsoleCommand** (7 connections) — `src/WINDOWS/Service/NLServiceConsoleCommand.cs`
- **NLServiceADB.ConnectOverWifiAsync()** (6 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **NLServiceADB.GetHardwareSerialAsync()** (6 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **ExInConnectionSupervisor.RunAsync()** (6 connections) — `src/WINDOWS/Integration/ExInConnectionSupervisor.cs`
- *... and 35 more nodes in this community*

## Relationships

- [Task](Task.md) (65 shared connections)
- [MainWindow](MainWindow.md) (14 shared connections)
- [TimeSpan](TimeSpan.md) (11 shared connections)
- [ExInOutputGeneration](ExInOutputGeneration.md) (11 shared connections)
- [ExInChecks.RunNativeAsync](ExInChecks.RunNativeAsync.md) (7 shared connections)
- [MainWindow.InitializeExInVE](MainWindow.InitializeExInVE.md) (7 shared connections)
- [NOVORA.ExInEngine](NOVORA.ExInEngine.md) (7 shared connections)
- [NLServiceADB.ShellAsync](NLServiceADB.ShellAsync.md) (6 shared connections)
- [NLServiceADB.ExecuteRawAsync](NLServiceADB.ExecuteRawAsync.md) (5 shared connections)
- [NLUIWindowMain](NLUIWindowMain.md) (5 shared connections)
- [NLUIWindowMain.InitializeVisionEngineRuntimeVE](NLUIWindowMain.InitializeVisionEngineRuntimeVE.md) (4 shared connections)
- [ExInCoreEngine](ExInCoreEngine.md) (4 shared connections)

## Source Files

- `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- `src/LINUX/tests/ExInDeviceProbe.cs`
- `src/WINDOWS/ExInEngine/ExInCoreEngine.cs`
- `src/WINDOWS/Integration/ExInConnectionSupervisor.cs`
- `src/WINDOWS/Integration/ExInControlSession.cs`
- `src/WINDOWS/Integration/ExInHidOutput.cs`
- `src/WINDOWS/Service/NLServiceConsoleCommand.cs`
- `tests/NOVORA.ExInSession.Tests/BoundaryFixtures.cs`

## Audit Trail

- EXTRACTED: 240 (80%)
- INFERRED: 61 (20%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*