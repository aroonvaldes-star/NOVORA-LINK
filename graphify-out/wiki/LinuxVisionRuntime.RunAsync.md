# LinuxVisionRuntime.RunAsync

> 38 nodes · cohesion 0.10

## Key Concepts

- **LinuxVisionRuntime.RunAsync()** (32 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxFfmpegVideoDecoder** (23 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **VideoSession** (21 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **VideoCodec** (13 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxFfmpegVideoDecoder.LinuxFfmpegVideoDecoder()** (10 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxVisionProtocolReader** (9 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionProtocolReader.ReadPacketAsync()** (9 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **VideoPacket** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionRecorder.WriteVideo()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionRecorder.cs`
- **LinuxVisionProtocolReader.OpenAsync()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionProtocol.cs** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionProtocolReader.ParseSession()** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionProtocolReader.ReadSessionAsync()** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **VideoSession.VideoSession()** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **VideoMessage** (5 connections) — `src/LINUX/VisionEngine/LinuxVisionRecorder.cs`
- **LinuxFfmpegVideoDecoder.ReadFramesAsync()** (4 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxFfmpegVideoDecoder.DisposeAsync()** (3 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxFfmpegVideoDecoder.SessionGeometryChanged()** (3 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxFfmpegVideoDecoder.ValidateIvfGeometry()** (3 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxFfmpegVideoDecoder.WriteIvfHeader()** (3 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxVisionDecoderInput.ForPacket()** (3 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxVisionDecoderInput** (2 connections) — `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- **LinuxAccelerationBackend.LinuxAccelerationBackend()** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionAcceleration.cs`
- **LinuxVisionProtocolReader.GetFfmpegDemuxer()** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- **LinuxVisionProtocolReader.LinuxVisionProtocolReader()** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- *... and 13 more nodes in this community*

## Relationships

- [Task](Task.md) (12 shared connections)
- [LinuxVisionAcceleration](LinuxVisionAcceleration.md) (7 shared connections)
- [LinuxVisionRecorder](LinuxVisionRecorder.md) (7 shared connections)
- [LinuxSdlVideoRenderer](LinuxSdlVideoRenderer.md) (5 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (5 shared connections)
- [system_text_json](system_text_json.md) (4 shared connections)
- [LinuxVisionInput](LinuxVisionInput.md) (4 shared connections)
- [Stream](Stream.md) (3 shared connections)
- [Matroska](Matroska.md) (3 shared connections)
- [LinuxVisionRuntime.PlayAudioAsync](LinuxVisionRuntime.PlayAudioAsync.md) (3 shared connections)
- [ILinuxVideoRenderer](ILinuxVideoRenderer.md) (2 shared connections)
- [VisionInputChecks.RunNative](VisionInputChecks.RunNative.md) (2 shared connections)

## Source Files

- `src/LINUX/VisionEngine/LinuxFfmpegVideoDecoder.cs`
- `src/LINUX/VisionEngine/LinuxVisionAcceleration.cs`
- `src/LINUX/VisionEngine/LinuxVisionProtocol.cs`
- `src/LINUX/VisionEngine/LinuxVisionRecorder.cs`
- `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`

## Audit Trail

- EXTRACTED: 113 (80%)
- INFERRED: 28 (20%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*