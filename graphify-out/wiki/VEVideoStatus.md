# VEVideoStatus

> 24 nodes · cohesion 0.10

## Key Concepts

- **VEVideoStatus** (24 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **VEVideoStates** (7 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **VECoreRuntime.Video_StatusChangedVE()** (6 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/VisionEngine/Core/VECoreRuntime.cs`
- **VECoreRuntime.Video_StatusChangedVE()** (6 connections) — `src/WINDOWS/VisionEngine/Core/VECoreRuntime.cs`
- **VECoreRuntime.DrainLatencyObservationsVE()** (5 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/VisionEngine/Core/VECoreRuntime.cs`
- **NLNVIDIAManager.UpdateDecoderVE()** (5 connections) — `src/WINDOWS/NVIDIA/NLNVIDIAManager.cs`
- **VECoreRuntime.DrainLatencyObservationsVE()** (5 connections) — `src/WINDOWS/VisionEngine/Core/VECoreRuntime.cs`
- **VEVideoStats** (5 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStats.cs`
- **VEVideoManager.ObserveLatencyOptimizationVE()** (4 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoManager.cs`
- **VEVideoStatus.CreateInitialVE()** (4 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **LEEgressLiveSession.OnVideoState()** (2 connections) — `PES_STM/src/NOVORA LINK/LinkEngine/Egress/LEEgressLiveSession.cs`
- **VEVideoStates.cs** (2 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **VEVideoStats.cs** (2 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStats.cs`
- **VEVideoStats.VEVideoStats()** (2 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStats.cs`
- **VEVideoStatus.VEVideoStatus()** (2 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **EndOfStream** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **Failed** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **Opening** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **Stopped** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **Streaming** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- **Acceleration** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **DecoderFallbackReason** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **DecoderName** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`
- **NvdecActive** (1 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`

## Relationships

- [VECoreRuntime](VECoreRuntime_2.md) (7 shared connections)
- [VEVideoManager](VEVideoManager.md) (5 shared connections)
- [VECoreRuntime](VECoreRuntime.md) (3 shared connections)
- [NLNVIDIAManager](NLNVIDIAManager.md) (3 shared connections)
- [NOVORA.VisionEngine.Video](NOVORA.VisionEngine.Video.md) (3 shared connections)
- [VEProfile](VEProfile.md) (2 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (2 shared connections)
- [LEEgressLiveSession](LEEgressLiveSession.md) (1 shared connections)
- [DateTimeOffset](DateTimeOffset.md) (1 shared connections)
- [VEMetricsSnapshot](VEMetricsSnapshot.md) (1 shared connections)
- [CancellationTokenSource](CancellationTokenSource.md) (1 shared connections)
- [VEMediaRecorder](VEMediaRecorder.md) (1 shared connections)

## Source Files

- `PES_STM/src/NOVORA LINK/LinkEngine/Egress/LEEgressLiveSession.cs`
- `PES_STM/streaming-backup/src/NOVORA LINK/VisionEngine/Core/VECoreRuntime.cs`
- `src/WINDOWS/NVIDIA/NLNVIDIAManager.cs`
- `src/WINDOWS/VisionEngine/Core/VECoreRuntime.cs`
- `src/WINDOWS/VisionEngine/Video/VEVideoManager.cs`
- `src/WINDOWS/VisionEngine/Video/VEVideoStates.cs`
- `src/WINDOWS/VisionEngine/Video/VEVideoStats.cs`
- `src/WINDOWS/VisionEngine/Video/VEVideoStatus.cs`

## Audit Trail

- EXTRACTED: 55 (92%)
- INFERRED: 5 (8%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*