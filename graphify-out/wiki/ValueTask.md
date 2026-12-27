# ValueTask

> 98 nodes · cohesion 0.04

## Key Concepts

- **ValueTask** (172 connections)
- **ReadOnlyMemory** (36 connections)
- **CountingStream** (18 connections) — `tests/NOVORA.FileProtocol.Tests/Benchmark/Program.cs`
- **NLFileMetadataV2** (17 connections) — `src/WINDOWS/Control/NLControlFileProtocolV2.cs`
- **INLFileReceiveTargetV2** (17 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **Target** (15 connections) — `src/ANDROID/AndroidStorage/NLAndroidFileStorageV2.cs`
- **Memory** (14 connections)
- **NLAndroidFileStorageV2.OpenAsync()** (12 connections) — `src/ANDROID/AndroidStorage/NLAndroidFileStorageV2.cs`
- **NLControlFileStorageV2.OpenAsync()** (12 connections) — `src/WINDOWS/Control/NLControlFileStorageV2.cs`
- **Target** (12 connections) — `src/WINDOWS/Control/NLControlFileStorageV2.cs`
- **VEExchangeLanFileV2.SendFileAsync()** (12 connections) — `src/WINDOWS/VisionEngine/Exchange/VEExchangeLanFileV2.cs`
- **Target** (11 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **Target** (11 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **VECoreRuntime.DisposeAsync()** (10 connections) — `PES_STM/streaming-backup/src/NOVORA LINK/VisionEngine/Core/VECoreRuntime.cs`
- **INLFileReceiveStorageV2.OpenAsync()** (10 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **INLFileReceiveTargetV2.CommitAsync()** (9 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **INLFileReceiveTargetV2.WriteAsync()** (9 connections) — `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- **CancelSealStorage.OpenAsync()** (9 connections) — `tests/NOVORA.FileProtocol.Tests/CancelSealRaceTests.cs`
- **NLControlFileStorageV2.GetDirectories()** (8 connections) — `src/WINDOWS/Control/NLControlFileStorageV2.cs`
- **VECoreRuntime.DisposeAsync()** (8 connections) — `src/WINDOWS/VisionEngine/Core/VECoreRuntime.cs`
- **Target.CommitAsync()** (7 connections) — `src/ANDROID/AndroidStorage/NLAndroidFileStorageV2.cs`
- **Target.CommitAsync()** (7 connections) — `src/LINUX/Files/NLControlFileStorageV2.cs`
- **Target.CommitAsync()** (7 connections) — `src/WINDOWS/Control/NLControlFileStorageV2.cs`
- **MemoryStorage.OpenAsync()** (7 connections) — `tests/NOVORA.FileProtocol.Tests/TestSupport.cs`
- **Target.WriteAsync()** (6 connections) — `src/ANDROID/AndroidStorage/NLAndroidFileStorageV2.cs`
- *... and 73 more nodes in this community*

## Relationships

- [Task](Task.md) (45 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2_2.md) (20 shared connections)
- [NLControlFileTransferV2](NLControlFileTransferV2.md) (20 shared connections)
- [VEProtocolCodec](VEProtocolCodec.md) (16 shared connections)
- [NLControlFileLeaseCoordinatorV2](NLControlFileLeaseCoordinatorV2.md) (12 shared connections)
- [CancelSealDuplex](CancelSealDuplex.md) (11 shared connections)
- [AckDelayStream](AckDelayStream.md) (9 shared connections)
- [VEExchangeLanFileSender](VEExchangeLanFileSender.md) (8 shared connections)
- [Guid](Guid.md) (7 shared connections)
- [TimeSpan](TimeSpan.md) (7 shared connections)
- [TaskCompletionSource](TaskCompletionSource.md) (6 shared connections)
- [Action](Action.md) (6 shared connections)

## Source Files

- `PES_STM/src/NOVORA LINK/LinkEngine/Egress/LEEgressLiveSession.cs`
- `PES_STM/streaming-backup/src/NOVORA LINK/VisionEngine/Core/VECoreRuntime.cs`
- `PES_STM/streaming-backup/tests/NOVORA.LinkEngine.Tests/Program.cs`
- `src/ANDROID/AndroidStorage/NLAndroidFileStorageV2.cs`
- `src/LINUX/Files/NLControlFileStorageV2.cs`
- `src/LINUX/Files/NLControlFileTransferV2.cs`
- `src/WINDOWS/Control/NLControlFileProtocolV2.cs`
- `src/WINDOWS/Control/NLControlFileStorageV2.cs`
- `src/WINDOWS/Control/NLControlFileTransferV2.cs`
- `src/WINDOWS/Integration/NLIntegrationRuntime.cs`
- `src/WINDOWS/UI/NLUIWindowMainExperimentalNetwork.cs`
- `src/WINDOWS/VisionEngine/Audio/VEAudioManager.cs`
- `src/WINDOWS/VisionEngine/Control/VEControlManager.cs`
- `src/WINDOWS/VisionEngine/Core/VECoreRuntime.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeClipboard.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeLanFileV2.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeLanTransport.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeTransfer.cs`
- `src/WINDOWS/VisionEngine/Exchange/VEExchangeUsbTransport.cs`
- `src/WINDOWS/VisionEngine/Protocol/VEProtocolWriter.cs`

## Audit Trail

- EXTRACTED: 460 (94%)
- INFERRED: 31 (6%)
- AMBIGUOUS: 0 (0%)

---

*Part of the graphify knowledge wiki. See [index](index.md) to navigate.*