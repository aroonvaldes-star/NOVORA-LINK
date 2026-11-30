# LinuxSdlVideoRenderer

> God node · 141 connections · `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs`

**Community:** [LinuxSdlVideoRenderer](LinuxSdlVideoRenderer.md)

## Connections by Relation

### calls
- LinuxVisionRuntime.RunAsync() `INFERRED`
- VisionInputChecks.RunNative() `INFERRED`
- VisionInputChecks.RunOutputsNative() `INFERRED`

### contains
- LinuxSdlVideoRenderer.cs `EXTRACTED`
- SdlFRect `EXTRACTED`
- SdlRenderTexture `EXTRACTED`
- SdlRenderPresent `EXTRACTED`
- SdlGetRendererName `EXTRACTED`
- SdlGetRenderOutputSize `EXTRACTED`
- SdlSetTextureScaleMode `EXTRACTED`
- SdlPumpEvents `EXTRACTED`
- SdlGetError `EXTRACTED`
- SdlEvent `EXTRACTED`
- SdlPollEvent `EXTRACTED`
- SdlGetWindowProperties `EXTRACTED`
- SdlGetPointerProperty `EXTRACTED`
- SdlAddEventWatch `EXTRACTED`
- SdlEventFilter `EXTRACTED`
- SdlRemoveEventWatch `EXTRACTED`
- SdlGetWindowId `EXTRACTED`
- SdlGetWindowSize `EXTRACTED`
- SdlStartTextInput `EXTRACTED`
- SdlStopTextInput `EXTRACTED`
- *…and 27 more `contains` connection(s) not listed (lowest-degree first to go)*

### defines
- Backend `EXTRACTED`
- FramesPresented `EXTRACTED`
- OutputWidth `EXTRACTED`
- OutputHeight `EXTRACTED`
- InputError `EXTRACTED`

### implements
- IDisposable `EXTRACTED`
- ILinuxVideoRenderer `EXTRACTED`

### method
- LinuxSdlVideoRenderer.LinuxSdlVideoRenderer() `EXTRACTED`
- LinuxSdlVideoRenderer.PollEvents() `EXTRACTED`
- LinuxSdlVideoRenderer.CreateWindowAt() `EXTRACTED`
- LinuxSdlVideoRenderer.EnsureSurface() `EXTRACTED`
- LinuxSdlVideoRenderer.CreateException() `EXTRACTED`
- LinuxSdlVideoRenderer.PresentOnUi() `EXTRACTED`
- LinuxSdlVideoRenderer.StartEventPump() `EXTRACTED`
- LinuxSdlVideoRenderer.TryInvokeOnUi() `EXTRACTED`
- LinuxSdlVideoRenderer.Present() `EXTRACTED`
- LinuxSdlVideoRenderer.UpdateSession() `EXTRACTED`
- LinuxSdlVideoRenderer.DrawCurrentFrame() `EXTRACTED`
- LinuxSdlVideoRenderer.PresentSwap() `EXTRACTED`
- LinuxSdlVideoRenderer.RefreshViewport() `EXTRACTED`
- LinuxSdlVideoRenderer.CreateWindowOnMonitor() `EXTRACTED`
- LinuxSdlVideoRenderer.RequestPump() `EXTRACTED`
- LinuxSdlVideoRenderer.FlushWindowPlacement() `EXTRACTED`
- LinuxSdlVideoRenderer.SaveWindowPlacement() `EXTRACTED`
- LinuxSdlVideoRenderer.ResolveMonitorOrDefault() `EXTRACTED`
- LinuxSdlVideoRenderer.OnPump() `EXTRACTED`
- LinuxSdlVideoRenderer.StopEventPump() `EXTRACTED`
- *…and 19 more `method` connection(s) not listed (lowest-degree first to go)*

### references
- IntPtr `EXTRACTED`
- LinuxVisionRuntime `EXTRACTED`
- LinuxVisionSettings `EXTRACTED`
- Exception `EXTRACTED`
- List `EXTRACTED`
- VideoSession `EXTRACTED`
- LinuxVisionInput `EXTRACTED`
- LinuxDisplayWakeWatcher `EXTRACTED`
- DispatcherTimer `EXTRACTED`
- SdlGetError `EXTRACTED`
- SdlQuitSubSystem `EXTRACTED`
- SdlAddEventWatch `EXTRACTED`
- SdlCreateRenderer `EXTRACTED`
- SdlCreateTexture `EXTRACTED`
- SdlCreateWindow `EXTRACTED`
- SdlDestroyRenderer `EXTRACTED`
- SdlDestroyTexture `EXTRACTED`
- SdlDestroyWindow `EXTRACTED`
- SdlFree `EXTRACTED`
- SdlGetClipboardData `EXTRACTED`
- *…and 25 more `references` connection(s) not listed (lowest-degree first to go)*

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*