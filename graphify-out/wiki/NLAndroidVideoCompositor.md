# NLAndroidVideoCompositor

> 47 nodes · cohesion 0.07

## Key Concepts

- **NLAndroidVideoCompositor** (33 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoEncoder.NLAndroidVideoEncoder()** (18 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLControlCaptureFramePacer** (13 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLAndroidVideoEncoder.DisposeAsync()** (12 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoCompositor.DisposeAsync()** (8 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoCompositor.NLAndroidVideoCompositor()** (8 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **HandlerThread** (8 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **Surface** (8 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidServiceVeLanCapture.DisposeVideoPipelineAsync()** (5 connections) — `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- **NLAndroidVideoCompositor.Initialize()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoCompositor.OnFrameAvailable()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoPacketQueue.Complete()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- **NLAndroidVideoCompositor.Draw()** (4 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **HandlerThread.QuitSafely()** (4 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidVideoCompositor.CreateBuffer()** (3 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoCompositor.CreateProgram()** (3 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoCompositor.PresentDeferred()** (3 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLAndroidVideoCompositor.ScheduleDeferred()** (3 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- **NLControlCaptureFramePacer.Tolerance()** (3 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureFramePacer.TryPresent()** (3 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **SurfaceTexture** (3 connections)
- **MediaCodec.CreateInputSurface()** (3 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodec.Dispose()** (3 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodec.Release()** (3 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **HandlerThread.Start()** (3 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- *... and 22 more nodes in this community*

## Relationships

- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (10 shared connections)
- [MediaCodec](MediaCodec.md) (10 shared connections)
- [Handler](Handler.md) (6 shared connections)
- [NLAndroidVideoPacketQueue](NLAndroidVideoPacketQueue.md) (6 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (4 shared connections)
- [Task](Task.md) (4 shared connections)
- [android_content](android_content.md) (4 shared connections)
- [NLAndroidServiceVeLanCapture.ConfigureVideoPipelineAsync](NLAndroidServiceVeLanCapture.ConfigureVideoPipelineAsync.md) (4 shared connections)
- [ValueTask](ValueTask.md) (2 shared connections)
- [NLControlCaptureTelemetryWindow](NLControlCaptureTelemetryWindow.md) (2 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (1 shared connections)
- [NLAndroidUILayout.Prepare](NLAndroidUILayout.Prepare.md) (1 shared connections)

## Source Files

- `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`

## Audit Trail

- EXTRACTED: 88 (68%)
- INFERRED: 41 (32%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*