# NLControlCaptureTelemetryWindow

> 23 nodes · cohesion 0.14

## Key Concepts

- **NLControlCaptureTelemetryWindow** (17 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **Queue** (9 connections)
- **NLControlCapturePolicy.cs** (9 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetry** (9 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetryWindow.Take()** (7 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLAndroidVideoEncoder.TakeTelemetry()** (6 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLControlCaptureTelemetryWindow.Add()** (6 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetryWindow.RecordQueueAge()** (5 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLAndroidServiceVeLanCapture.CaptureTelemetryResponse()** (4 connections) — `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- **NLAndroidVideoEncoder.PacketDequeued()** (4 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoService.CaptureTelemetryResponse()** (4 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`
- **NLControlCaptureTelemetrySequencer** (4 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetrySequencer.Stamp()** (4 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetryWindow.RecordWrite()** (4 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlInputResponse** (4 connections) — `src/WINDOWS/Control/NLControlProtocol.cs`
- **VECaptureTelemetrySnapshot** (4 connections) — `src/WINDOWS/VisionEngine/Control/VEControlManager.cs`
- **NLAndroidVideoPacketQueue.RecordOldestAge()** (3 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- **NLControlCaptureTelemetryWindow.P95()** (3 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetry.NLControlCaptureTelemetry()** (2 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetryWindow.BeginWrite()** (2 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlCaptureTelemetryWindow.RecordDrop()** (2 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **NLControlInputResponse.NLControlInputResponse()** (1 connections) — `src/WINDOWS/Control/NLControlProtocol.cs`
- **VECaptureTelemetrySnapshot.VECaptureTelemetrySnapshot()** (1 connections) — `src/WINDOWS/VisionEngine/Control/VEControlManager.cs`

## Relationships

- [NLAndroidVideoPacketQueue](NLAndroidVideoPacketQueue.md) (9 shared connections)
- [Stream](Stream.md) (5 shared connections)
- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (4 shared connections)
- [MediaCodec](MediaCodec.md) (4 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (3 shared connections)
- [NOVORA.Control](NOVORA.Control.md) (2 shared connections)
- [NLAndroidVideoCompositor](NLAndroidVideoCompositor.md) (2 shared connections)
- [VEControlManager](VEControlManager.md) (2 shared connections)
- [TimeSpan](TimeSpan.md) (2 shared connections)
- [NLNetworkControlProbe](NLNetworkControlProbe.md) (1 shared connections)
- [MainWindow](MainWindow.md) (1 shared connections)
- [ExInManager](ExInManager.md) (1 shared connections)

## Source Files

- `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`
- `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- `src/WINDOWS/Control/NLControlProtocol.cs`
- `src/WINDOWS/VisionEngine/Control/VEControlManager.cs`

## Audit Trail

- EXTRACTED: 64 (81%)
- INFERRED: 15 (19%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*