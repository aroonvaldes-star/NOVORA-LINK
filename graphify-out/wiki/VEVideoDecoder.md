# VEVideoDecoder

> 130 nodes · cohesion 0.02

## Key Concepts

- **VEVideoDecoder** (72 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEAudioDecoder** (60 connections) — `src/WINDOWS/VisionEngine/Audio/VEAudioDecoder.cs`
- **VEAudioDecoder.LoadExportsVE()** (22 connections) — `src/WINDOWS/VisionEngine/Audio/VEAudioDecoder.cs`
- **VEVideoDecoder.LoadExportsVE()** (21 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEVideoDecoder.InitializeVE()** (13 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEAudioDecoder.InitializeVE()** (9 connections) — `src/WINDOWS/VisionEngine/Audio/VEAudioDecoder.cs`
- **VEVideoDecoder.DrainFramesVE()** (9 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEVideoDecoder.CreateVEVideoFfmpegException()** (8 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEAudioDecoder.DecodeVE()** (7 connections) — `src/WINDOWS/VisionEngine/Audio/VEAudioDecoder.cs`
- **VEVideoDecoder.FallBackToSoftwareVE()** (7 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEProtocolExtensions.GetFfmpegDecoderNameVE()** (5 connections) — `src/WINDOWS/VisionEngine/Protocol/VEProtocolExtensions.cs`
- **VEVideoDecoder.ConfigureVE()** (5 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEVideoDecoder.OpenDecoderVE()** (5 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **VEVideoDecoder.ThrowIfDisposedVE()** (5 connections) — `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`
- **AvcodecAllocContext3Delegate** (4 connections)
- **AvcodecFindDecoderByNameDelegate** (4 connections)
- **AvcodecFreeContextDelegate** (4 connections)
- **AvcodecOpen2Delegate** (4 connections)
- **AvcodecReceiveFrameDelegate** (4 connections)
- **AvcodecSendPacketDelegate** (4 connections)
- **AvFrameAllocDelegate** (4 connections)
- **AvFrameFreeDelegate** (4 connections)
- **AvFrameUnrefDelegate** (4 connections)
- **AvFreeDelegate** (4 connections)
- **AvMallocDelegate** (4 connections)
- *... and 105 more nodes in this community*

## Relationships

- [IntPtr](IntPtr.md) (14 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (11 shared connections)
- [VEVideoManager](VEVideoManager.md) (9 shared connections)
- [VEAudioManager](VEAudioManager.md) (6 shared connections)
- [VEProfile](VEProfile.md) (6 shared connections)
- [NOVORA.VisionEngine.Video](NOVORA.VisionEngine.Video.md) (4 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (3 shared connections)
- [NLServiceNovoraPaths](NLServiceNovoraPaths.md) (2 shared connections)
- [IDisposable](IDisposable.md) (2 shared connections)
- [VisionExchangeChecks.LiveRuntimeAsync](VisionExchangeChecks.LiveRuntimeAsync.md) (1 shared connections)
- [LinuxSdlVideoRenderer.CreateWindowAt](LinuxSdlVideoRenderer.CreateWindowAt.md) (1 shared connections)
- [LinuxSdlAudioPlayer](LinuxSdlAudioPlayer.md) (1 shared connections)

## Source Files

- `src/WINDOWS/NVIDIA/NLNVIDIADecoder.cs`
- `src/WINDOWS/VisionEngine/Audio/VEAudioDecoder.cs`
- `src/WINDOWS/VisionEngine/Protocol/VEProtocolExtensions.cs`
- `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs`

## Audit Trail

- EXTRACTED: 264 (97%)
- INFERRED: 8 (3%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*