# Android — LINK Control

[← Volver al índice](index.md)

- **Carpeta:** `src/ANDROID/`
- **Total en el grafo:** **765 nodos**.
- **Rol:** aplicación compañera en Android que gestiona la conexión autorizada con la PC, captura de pantalla y audio (`MediaProjection` / `MediaCodec`), control remoto por accesibilidad, almacenamiento (`files_v2`) y el túnel VPN de **LinkEngine**.

## Distribución por módulo

| Módulo | Nodos |
| --- | ---: |
| `AndroidUI` | **324** |
| `AndroidVideo` | **199** |
| `AndroidService` | **163** |
| `AndroidStorage` | **40** |
| `AndroidVpn` | **36** |
| `Core` | **3** |

## Nodos principales (hubs)

| Símbolo / Hub | Conexiones | Archivo |
| --- | ---: | --- |
| `NLAndroidUIActivity` | 207 | `src/ANDROID/AndroidUI/NLAndroidUIActivity.cs` |
| `NLAndroidServiceControl` | 67 | `src/ANDROID/AndroidService/NLAndroidServiceControl.cs` |
| `NLAndroidControlAccessibilityService` | 44 | `src/ANDROID/AndroidVideo/NLAndroidControlAccessibilityService.cs` |
| `NLAndroidServiceVeLanCapture` | 43 | `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs` |
| `NLAndroidVideoService` | 39 | `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs` |
| `NLAndroidVideoEncoder` | 39 | `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs` |
| `NLAndroidVpnService` | 38 | `src/ANDROID/AndroidVpn/NLAndroidVpnService.cs` |
| `NLAndroidVideoCompositor` | 33 | `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs` |
| `NLAndroidUIActivity.OnCreate()` | 33 | `src/ANDROID/AndroidUI/NLAndroidUIActivity.cs` |
| `NLAndroidVideoPacketQueue` | 29 | `src/ANDROID/AndroidVideo/NLAndroidVideoPacketQueue.cs` |

## Conexiones clave
- **263 enlaces** con **Windows** (control, video, confianza/emparejamiento y `AndroidService`).
- **6 enlaces** directos con **Linux** en el grafo AST actual.
- En el grafo local, `NLAndroidUIActivity` tiene **207 enlaces** y actúa como el centro de la interfaz móvil.

> Ver también: [Arquitectura general](arquitectura.md) · [Cloudflare Relay](relay-cloudflare.md) · [Glosario](glosario.md)
