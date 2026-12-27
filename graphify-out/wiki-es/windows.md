# Cliente Windows (WPF)

[← Volver al índice](index.md)

- **Carpeta:** `src/WINDOWS/`
- **Total en el grafo:** **5,341 nodos** (el subsistema más grande del repositorio).

## Distribución por módulo

| Módulo | Nodos |
| --- | ---: |
| `VisionEngine` | **1,690** |
| `UI` | **835** |
| `LinkEngine` | **722** |
| `Control` | **642** |
| `ExInEngine` | **473** |
| `Service` | **305** |
| `Streaming` | **258** |
| `Model` | **89** |
| `Network` | **79** |
| `Integration` | **63** |
| `ViewModel` | **52** |
| `NVIDIA` | **47** |
| `Discovery` | **25** |
| `Resource` | **22** |
| `Contracts` | **19** |
| `Application` | **12** |
| `Core` | **6** |
| `Property` | **1** |

## Nodos principales (hubs)

| Símbolo / Hub | Conexiones | Archivo |
| --- | ---: | --- |
| `NLUIWindowMain` | 480 | `src/WINDOWS/UI/NLUIWindowMain.xaml.cs` |
| `NLStreamingService` | 119 | `src/WINDOWS/Streaming/NLStreamingService.cs` |
| `ExInManager` | 114 | `src/WINDOWS/ExInEngine/ExInManager.cs` |
| `VEVideoDecoder` | 100 | `src/WINDOWS/VisionEngine/Video/VEVideoDecoder.cs` |
| `NOVORA.Control` | 97 | `src/WINDOWS/Control/NLAccelerationProfile.cs` |
| `TextBlock` | 96 | `src/WINDOWS/UI/NLUIWindowMain.xaml` |
| `ExInSdl` | 86 | `src/WINDOWS/ExInEngine/ExInSdl.cs` |
| `NovoraRelay/src/main.rs` | 83 | `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/main.rs` |
| `NLStreamSettings` | 78 | `src/WINDOWS/Streaming/NLStreamingService.cs` |
| `VERendererDevice` | 72 | `src/WINDOWS/VisionEngine/Renderer/VERendererDevice.cs` |

## El puente central: `NLUIWindowMain`

`NLUIWindowMain` concentra **480 conexiones** repartidas en archivos parciales (`partial class`):
- `NLUIWindowMain.xaml.cs` (90 enlaces): estado general, navegación y `NLViewModelMain`.
- `NLUIWindowMainVisionEngine.cs` (77 enlaces): captura, decodificación, semáforos y ciclo de vida de video.
- `NLUIWindowMainStreaming.cs` (69 enlaces): `NLStreamingService`, configuración y vista previa GDI.
- `NLUIWindowMainExperimentalNetwork.cs` (24 enlaces): pruebas de red experimental.
- `NLUIWindowMainAndroidControl.cs` (19 enlaces): `NLControlTrustServer` y enlace con Android.
- `NLUIWindowMainLinkSpeedTest.cs` (16), `VisionExchange` (13), `AndroidLan` (12), `AutomaticUsb` (12), `AndroidTrust` (11), `DiscoveryLifecycle` (11), `Motion` (11).

> Ver también: [Arquitectura general](arquitectura.md) · [Linux (Avalonia)](linux.md) · [Glosario](glosario.md)
