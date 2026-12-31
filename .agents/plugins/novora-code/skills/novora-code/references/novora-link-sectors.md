# Sectores de NOVORA-LINK

| Clave | Sector | Rutas principales |
| :--- | :--- | :--- |
| `VE` | VisionEngine | `src/WINDOWS/VisionEngine`, `src/WINDOWS/NVIDIA`, `src/LINUX/VisionEngine`, `src/ANDROID/AndroidVideo` |
| `ExIn` | ExInEngine | `src/WINDOWS/ExInEngine`, `src/WINDOWS/Integration`, `src/WINDOWS/Contracts/Input`, `src/LINUX/ExInEngine` |
| `LE` | LinkEngine | `src/WINDOWS/LinkEngine`, `src/LINUX/LinkEngine`, `src/ANDROID/AndroidVpn`, `src/RELAY/src` |
| `Funciones` | Funciones | `src/WINDOWS/Control`, `src/WINDOWS/Service`, `src/WINDOWS/Discovery`, `src/WINDOWS/Network`, `src/WINDOWS/Configuration`, `src/WINDOWS/Model`, `src/LINUX/Control`, `src/LINUX/Files`, `src/ANDROID/AndroidService`, `src/ANDROID/AndroidStorage`, `src/INSTALLER`, `scripts` |
| `UXUI` | UX/UI | `src/WINDOWS/UI`, `src/WINDOWS/ViewModel`, `src/WINDOWS/Application`, `src/LINUX/MainWindow*.cs`, `src/LINUX/LinuxTheme.cs`, `src/ANDROID/AndroidUI`, `src/ANDROID/Resources` |
| `RECLIVE` | REC/LIVE | `src/WINDOWS/Streaming`, `src/LINUX/Streaming`, `src/WINDOWS/UI/NLUIWindowMainStreaming.cs`, `src/LINUX/MainWindow.Streaming.cs`, `src/ANDROID/AndroidVideo/NLAndroidAudioCapture.cs` |
| `Rust` | Rust | `src/RUST`, `src/LINUX/LinkRelay`, `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay` |

La fuente de estas rutas es `scripts/sectors.json`. Algunas rutas pertenecen a dos sectores: el bloqueo decide quién edita.

## Plataformas obligatorias
- **Windows**: `src/WINDOWS/`, `tests/WINDOWS/`
- **Linux**: `src/LINUX/`, `tests/LINUX/`
- **Android**: `src/ANDROID/` (LINK Control)
- **Apple / macOS**: `src/APPLE/`, `tests/APPLE/`; comparte código de `src/LINUX` y `src/WINDOWS` (workflow `macos.yml`)
- **Rust**: `src/RUST/` (escritorio Linux y Windows) y los dos relays; `tests/Common/verify-control-v1-contract.mjs` para el contrato
