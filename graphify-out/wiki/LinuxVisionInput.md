# LinuxVisionInput

> 31 nodes · cohesion 0.15

## Key Concepts

- **LinuxVisionInput** (19 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxSdlVideoRenderer.PollEvents()** (16 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **VisionInputChecks.RunAsync()** (14 connections) — `src/LINUX/tests/VisionInputChecks.cs`
- **LinuxVisionInput.Emit()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **InputCommand** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.Key()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.ReleaseAll()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.Button()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **InputCommand.InputCommand()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.Motion()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.Scroll()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxVisionInput.Text()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxSdlVideoRenderer.RefreshViewport()** (5 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.RequestPump()** (5 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxVisionInput.UpdateViewport()** (5 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxSdlVideoRenderer.FlushWindowPlacement()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.HandleDrop()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.NormalizeDropPath()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.OnPump()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.SaveWindowPlacement()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.StopEventPump()** (4 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxVisionInput.TryMap()** (4 connections) — `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- **LinuxDisplayWakeWatcher.Dispose()** (3 connections) — `src/LINUX/VisionEngine/LinuxDisplayWakeWatcher.cs`
- **LinuxSdlVideoRenderer.EnableTimerFallback()** (3 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- **LinuxSdlVideoRenderer.ReleaseOnUiVE()** (3 connections) — `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- *... and 6 more nodes in this community*

## Relationships

- [LinuxSdlVideoRenderer](LinuxSdlVideoRenderer.md) (14 shared connections)
- [LinuxSdlVideoRenderer.CreateWindowAt](LinuxSdlVideoRenderer.CreateWindowAt.md) (5 shared connections)
- [LinuxVisionRuntime.RunAsync](LinuxVisionRuntime.RunAsync.md) (4 shared connections)
- [VisionInputChecks.RunNative](VisionInputChecks.RunNative.md) (3 shared connections)
- [VisionExchangeChecks.LiveRuntimeAsync](VisionExchangeChecks.LiveRuntimeAsync.md) (2 shared connections)
- [Task](Task.md) (1 shared connections)
- [LinuxDisplayWakeWatcher](LinuxDisplayWakeWatcher.md) (1 shared connections)
- [LinuxSdlVideoRenderer.TryInvokeOnUi](LinuxSdlVideoRenderer.TryInvokeOnUi.md) (1 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (1 shared connections)
- [Dictionary](Dictionary.md) (1 shared connections)
- [NLUIWindowMain.QueueAutomaticUsb](NLUIWindowMain.QueueAutomaticUsb.md) (1 shared connections)
- [system_text_json](system_text_json.md) (1 shared connections)

## Source Files

- `src/LINUX/VisionEngine/LinuxDisplayWakeWatcher.cs`
- `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`
- `src/LINUX/VisionEngine/LinuxVisionInput.cs`
- `src/LINUX/tests/VisionInputChecks.cs`

## Audit Trail

- EXTRACTED: 88 (81%)
- INFERRED: 20 (19%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*