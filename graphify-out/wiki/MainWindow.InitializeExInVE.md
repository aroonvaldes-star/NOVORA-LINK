# MainWindow.InitializeExInVE

> 27 nodes · cohesion 0.11

## Key Concepts

- **MainWindow.InitializeExInVE()** (17 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **ExInControlBridge.HandleAsync()** (11 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **ExInControlBridge.CaptureSnapshot()** (10 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **ILinuxExInControl** (8 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **ExInControlBridge** (8 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **LinuxControlExIn** (7 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **MainWindow.ApplyExInRuntimeStateAsync()** (7 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **LinuxExInControl.cs** (6 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **LinuxControlExInTelemetry** (5 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **MainWindow.ShutdownExInAsync()** (5 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **LinkAdb** (5 connections) — `src/LINUX/MainWindow.LinkSession.cs`
- **ExInManager.SetGameStickSensitivityVE()** (5 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ExInManager.SetPointerSensitivityVE()** (5 connections) — `src/WINDOWS/ExInEngine/ExInManager.cs`
- **ILinuxExInControl.CaptureSnapshot()** (4 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **LinuxControlExInCalibration** (4 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **LinuxExInEngineState** (4 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **NLServiceADB.NLServiceADB()** (4 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **MainWindow.ExInGameStickSensitivityChangedVE()** (4 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **MainWindow.ExInPointerSensitivityChangedVE()** (4 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **RangeBaseValueChangedEventArgs** (2 connections)
- **LinuxControlExInCalibration.LinuxControlExInCalibration()** (2 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **LinuxControlExInTelemetry.LinuxControlExInTelemetry()** (2 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **ExInControlBridge.ExInControlBridge()** (2 connections) — `src/LINUX/MainWindow.ExIn.cs`
- **EngineState** (1 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- **LinuxControlExIn.LinuxControlExIn()** (1 connections) — `src/LINUX/ExInEngine/LinuxExInControl.cs`
- *... and 2 more nodes in this community*

## Relationships

- [MainWindow](MainWindow.md) (12 shared connections)
- [NLServiceADB](NLServiceADB.md) (7 shared connections)
- [Task](Task.md) (6 shared connections)
- [ExInCoreEngine](ExInCoreEngine.md) (4 shared connections)
- [ExInChecks.RunNativeAsync](ExInChecks.RunNativeAsync.md) (4 shared connections)
- [LinuxControlServer](LinuxControlServer.md) (3 shared connections)
- [NLUIWindowMain.InitializeVisionEngineRuntimeVE](NLUIWindowMain.InitializeVisionEngineRuntimeVE.md) (3 shared connections)
- [ExInManager](ExInManager.md) (3 shared connections)
- [ExInOutputGeneration](ExInOutputGeneration.md) (2 shared connections)
- [avalonia](avalonia.md) (1 shared connections)
- [LinuxControlHost](LinuxControlHost.md) (1 shared connections)
- [DateTimeOffset](DateTimeOffset.md) (1 shared connections)

## Source Files

- `src/LINUX/ExInEngine/LinuxExInControl.cs`
- `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- `src/LINUX/MainWindow.ExIn.cs`
- `src/LINUX/MainWindow.LinkSession.cs`
- `src/WINDOWS/ExInEngine/ExInManager.cs`

## Audit Trail

- EXTRACTED: 61 (64%)
- INFERRED: 34 (36%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*