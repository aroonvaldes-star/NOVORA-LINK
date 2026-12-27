# MediaCodec

> 84 nodes · cohesion 0.04

## Key Concepts

- **MediaCodec** (49 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidVideoEncoder** (38 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **MediaFormat** (15 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidVideoEncoder.OnOutputBufferAvailable()** (14 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoder.RequestKeyFrame()** (11 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoder.ConfigureFormat()** (10 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLControlKeyframeGate** (7 connections) — `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- **BufferInfo** (7 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidVideoEncoder.OnOutputFormatChanged()** (6 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoder.TrySetTargetBitrate()** (6 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **ByteBuffer** (6 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **Callback** (5 connections)
- **NLAndroidVideoEncoder.CreateFormat()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoder.HandleQueueResult()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoderConfiguration.Configure()** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoderConfiguration.cs`
- **NLAndroidVideoQueueResult** (5 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- **Callback** (5 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodec.Configure()** (5 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **NLAndroidVideoEncoder.Start()** (4 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- **NLAndroidVideoEncoderConfiguration.Options()** (4 connections) — `src/ANDROID/AndroidVideo/NLAndroidVideoEncoderConfiguration.cs`
- **PaletteVE.Create()** (4 connections) — `src/WINDOWS/UI/NLUIExInDynamicCalibrationView.cs`
- **ByteBuffer.Get()** (4 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodec.SetCallback()** (4 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodec.SetParameters()** (4 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- **MediaCodecBufferFlags** (4 connections) — `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`
- *... and 59 more nodes in this community*

## Relationships

- [NLAndroidVideoPacketQueue](NLAndroidVideoPacketQueue.md) (11 shared connections)
- [NLAndroidVideoCompositor](NLAndroidVideoCompositor.md) (10 shared connections)
- [NLAndroidServiceVeLanCapture](NLAndroidServiceVeLanCapture.md) (8 shared connections)
- [android_content](android_content.md) (7 shared connections)
- [NLControlCaptureTelemetryWindow](NLControlCaptureTelemetryWindow.md) (4 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (4 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (3 shared connections)
- [MediaCodecInfo](MediaCodecInfo.md) (3 shared connections)
- [Action](Action.md) (2 shared connections)
- [Handler](Handler.md) (2 shared connections)
- [NLAndroidServiceVeLanCapture.ConfigureVideoPipelineAsync](NLAndroidServiceVeLanCapture.ConfigureVideoPipelineAsync.md) (2 shared connections)
- [NLNetworkPolicy](NLNetworkPolicy.md) (2 shared connections)

## Source Files

- `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoEncoderConfiguration.cs`
- `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs`
- `src/WINDOWS/Control/NLControlCapturePolicy.cs`
- `src/WINDOWS/UI/NLUIExInDynamicCalibrationView.cs`
- `tests/NOVORA.AndroidVideoEncoder.Tests/AndroidBoundary.cs`

## Audit Trail

- EXTRACTED: 168 (83%)
- INFERRED: 35 (17%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*