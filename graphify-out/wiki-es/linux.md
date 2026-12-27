# Cliente Linux (Avalonia)

[← Volver al índice](index.md)

- **Carpeta:** `src/LINUX/`
- **Total en el grafo:** **2,178 nodos**.
- **Interfaz:** Avalonia UI con renderizado de video/audio vía **SDL** y decodificación **FFmpeg**.

## Distribución por módulo

| Módulo | Nodos |
| --- | ---: |
| `VisionEngine` | **697** |
| `Control` | **457** |
| `LinkRelay` | **208** |
| `ExInEngine` | **186** |
| `UI/Main` | **184** |
| `Files` | **173** |
| `Streaming` | **146** |
| `ExIn` | **67** |
| `Vision` | **42** |
| `LinkEngine` | **17** |
| `Properties` | **1** |

## Nodos principales (hubs)

| Símbolo / Hub | Conexiones | Archivo |
| --- | ---: | --- |
| `MainWindow` | 305 | `src/LINUX/MainWindow.ExIn.cs` |
| `LinuxSdlVideoRenderer` | 165 | `src/LINUX/VisionEngine/LinuxSdlVideoRenderer.cs` |
| `LinuxControlServer` | 94 | `src/LINUX/Control/LinuxControlServer.cs` |
| `LinuxControlHost` | 91 | `src/LINUX/Control/LinuxControlHost.cs` |
| `ExInSdl` | 87 | `src/LINUX/ExInEngine/LinuxExInSdl.cs` |
| `LinkRelay/src/main.rs` | 83 | `src/LINUX/LinkRelay/src/main.rs` |
| `MainWindow.SetMessage()` | 75 | `src/LINUX/MainWindow.cs` |
| `MainWindow.BuildStreamingPage()` | 60 | `src/LINUX/MainWindow.Streaming.cs` |
| `NLControlFileTransferV2` | 59 | `src/LINUX/Files/NLControlFileTransferV2.cs` |
| `LinuxVisionRuntime` | 58 | `src/LINUX/VisionEngine/LinuxVisionRuntime.cs` |

## Observaciones de arquitectura
- **`MainWindow`** (305 enlaces) y **`LinuxSdlVideoRenderer`** (165 enlaces) son los dos ejes principales de Linux.
- Comparte **288 enlaces** conceptuales/de paridad con Windows y **166** con la suite de pruebas (`tests/LINUX`).
- En el reporte de Graphify se marcó que `MainWindow` (cohesión `0.038`) y `LinuxSdlVideoRenderer` (cohesión `0.031`) son candidatos a dividirse en módulos más pequeños si en el futuro se refactoriza.

> Ver también: [Windows (WPF)](windows.md) · [Android (LINK Control)](android.md) · [Glosario](glosario.md)
