# RtmpLoopbackProxy

> 9 nodes · cohesion 0.39

## Key Concepts

- **RtmpLoopbackProxy** (12 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **NLStreamingService.StartFfmpeg()** (12 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.PumpOutboundWithReplacementAsync()** (6 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.AcceptAndRelayAsync()** (5 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.Dispose()** (4 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.RtmpLoopbackProxy()** (4 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.ReplaceFirst()** (3 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **RtmpLoopbackProxy.BuildSameLengthToken()** (2 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`
- **LocalFfmpegUrl** (1 connections) — `src/WINDOWS/Streaming/NLStreamingService.cs`

## Relationships

- [NLStreamingService](NLStreamingService.md) (4 shared connections)
- [Task](Task.md) (4 shared connections)
- [NLStreamingService.StartAsync](NLStreamingService.StartAsync.md) (4 shared connections)
- [NLStreamMonitorSample](NLStreamMonitorSample.md) (3 shared connections)
- [CancellationTokenSource](CancellationTokenSource.md) (1 shared connections)
- [LinuxVisionRuntime](LinuxVisionRuntime.md) (1 shared connections)
- [IDisposable](IDisposable.md) (1 shared connections)
- [Stream](Stream.md) (1 shared connections)
- [List](List.md) (1 shared connections)
- [NLStreamSettings](NLStreamSettings.md) (1 shared connections)

## Source Files

- `src/WINDOWS/Streaming/NLStreamingService.cs`

## Audit Trail

- EXTRACTED: 32 (91%)
- INFERRED: 3 (9%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*