# LinuxVisionRuntime.PlayAudioAsync

> 16 nodes · cohesion 0.17

## Key Concepts

- **LinuxVisionRuntime.PlayAudioAsync()** (17 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxVisionRuntime.ReadResponsesAsync()** (8 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxVisionRuntime.Notify()** (7 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxAudioProtocolReader** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxAudioProtocolReader.ReadPacketAsync()** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxVisionRuntime.CaptureAsync()** (6 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxAudioProtocolReader.OpenAsync()** (5 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxVisionRuntime.SetClipboardAsync()** (5 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **AudioPacket** (4 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxPngWriter** (4 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- **LinuxVisionRuntime.QueueInput()** (4 connections) — `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`
- **LinuxPngWriter.Write()** (3 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- **LinuxPngWriter.WriteChunk()** (3 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- **AudioPacket.AudioPacket()** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxAudioProtocolReader.LinuxAudioProtocolReader()** (2 connections) — `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- **LinuxPngWriter.BuildCrcTable()** (1 connections) — `src/LINUX/VisionEngine/LinuxVisionExchange.cs`

## Relationships

- [Task](Task.md) (12 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (8 shared connections)
- [LinuxFfmpegAudioDecoder](LinuxFfmpegAudioDecoder.md) (5 shared connections)
- [Stream](Stream.md) (5 shared connections)
- [LinuxVisionRuntime.RunAsync](LinuxVisionRuntime.RunAsync.md) (3 shared connections)
- [LinuxSdlAudioPlayer](LinuxSdlAudioPlayer.md) (3 shared connections)
- [NOVORA.VisionEngine.Video](NOVORA.VisionEngine.Video.md) (2 shared connections)
- [VisionExchangeChecks.LiveRuntimeAsync](VisionExchangeChecks.LiveRuntimeAsync.md) (2 shared connections)
- [system_text_json](system_text_json.md) (1 shared connections)
- [LinuxVisionRecorder](LinuxVisionRecorder.md) (1 shared connections)
- [LERelayPolicyProtocol](LERelayPolicyProtocol.md) (1 shared connections)

## Source Files

- `src/LINUX/VisionEngine/LinuxVisionAudio.cs`
- `src/LINUX/VisionEngine/LinuxVisionExchange.cs`
- `src/LINUX/VisionEngine/LinuxVisionRuntime.cs`

## Audit Trail

- EXTRACTED: 51 (81%)
- INFERRED: 12 (19%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*