# PlatformRuntime

> 24 nodes · cohesion 0.12

## Key Concepts

- **PlatformRuntime** (20 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.LoadSdl3()** (9 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.ResolveTool()** (9 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetConfigDirectory()** (7 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetHomeDirectory()** (5 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetMacLibraryDirectories()** (5 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.LoadFfmpegAudioLibraries()** (5 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.TryLoadDylib()** (5 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetToolSearchDirectories()** (4 connections) — `src/LINUX/PlatformRuntime.cs`
- **PushEvent** (3 connections)
- **NLServiceNovoraPaths.NLServiceNovoraPaths()** (3 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **PlatformRuntime.cs** (3 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.AddIfValid()** (3 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetDataDirectory()** (3 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformRuntime.GetStateDirectory()** (3 connections) — `src/LINUX/PlatformRuntime.cs`
- **VisionRuntimeChecks.PushWindowClose()** (3 connections) — `src/LINUX/tests/VisionRuntimeChecks.cs`
- **Adb** (2 connections) — `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- **FilePath** (2 connections) — `src/LINUX/ExInEngine/LinuxExInSettings.cs`
- **LogPath** (2 connections) — `src/LINUX/Files/LinuxFileDiagnostics.cs`
- **FilePath** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionWindowPlacement.cs`
- **AssemblyName** (1 connections) — `src/LINUX/PlatformRuntime.cs`
- **DefaultRecordingFolderName** (1 connections) — `src/LINUX/PlatformRuntime.cs`
- **IsMacOS** (1 connections) — `src/LINUX/PlatformRuntime.cs`
- **PlatformName** (1 connections) — `src/LINUX/PlatformRuntime.cs`

## Relationships

- [Task](Task.md) (4 shared connections)
- [LinuxTrustStore](LinuxTrustStore.md) (3 shared connections)
- [IntPtr](IntPtr.md) (3 shared connections)
- [VisionInputChecks.RunNative](VisionInputChecks.RunNative.md) (2 shared connections)
- [NLServiceNovoraPaths](NLServiceNovoraPaths.md) (2 shared connections)
- [Button](Button.md) (2 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (2 shared connections)
- [VisionExchangeChecks.LiveRuntimeAsync](VisionExchangeChecks.LiveRuntimeAsync.md) (1 shared connections)
- [MainWindow.InitializeExInVE](MainWindow.InitializeExInVE.md) (1 shared connections)
- [ExInChecks.RunNativeAsync](ExInChecks.RunNativeAsync.md) (1 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (1 shared connections)
- [NOVORA.VisionEngine.Video](NOVORA.VisionEngine.Video.md) (1 shared connections)

## Source Files

- `src/LINUX/ExInEngine/LinuxExInPlatform.cs`
- `src/LINUX/ExInEngine/LinuxExInSettings.cs`
- `src/LINUX/Files/LinuxFileDiagnostics.cs`
- `src/LINUX/PlatformRuntime.cs`
- `src/LINUX/VisionEngine/LinuxVisionWindowPlacement.cs`
- `src/LINUX/tests/VisionRuntimeChecks.cs`

## Audit Trail

- EXTRACTED: 68 (99%)
- INFERRED: 1 (1%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*