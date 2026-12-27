# Arquitectura general de NOVORA-LINK

[← Volver al índice](index.md)

NOVORA-LINK conecta un **teléfono Android (`LINK Control`)** con un **PC Windows o Linux** para captura de pantalla y audio de baja latencia, control remoto, red/túnel (`LinkEngine`), periféricos/gamepad (`ExInEngine`) e intercambio de archivos (`files_v2`). También incluye un **núcleo en Rust** y un **relay en Cloudflare Workers** para sesiones remotas.

```mermaid
flowchart LR
    AND["Android · LINK Control (765)"]
    WIN["Windows · WPF (5,341)"]
    LNX["Linux · Avalonia (2,178)"]
    RST["Rust Core / Relay (533)"]
    CF["Cloudflare novora-relay (37)"]
    TST["Tests (210)"]

    AND -- "USB / LAN (263)" --> WIN
    AND -- "LAN / Control (6)" --> LNX
    WIN <-- "Paridad y protocolos (288)" --> LNX
    WIN --- TST
    LNX --- TST
    WIN -. "WebSocket binario" .-> CF
    AND -. "WebSocket binario" .-> CF
    LNX -. "WebSocket binario" .-> CF
    RST -. "Relay / Núcleo futuro" .-> WIN
```

## Puentes reales medidos en el grafo

| Conexión entre plataformas | Enlaces reales |
| --- | ---: |
| **Linux ↔ Windows** | **288** |
| **Android ↔ Windows** | **263** |
| **Tests ↔ Windows** | **234** |
| **Linux ↔ Tests** | **166** |
| **Android ↔ Linux** | **6** |
| **Raíz/Config ↔ Tests** | **4** |
| **Installer ↔ Windows** | **3** |
| **Apple ↔ Linux** | **2** |
| **Android ↔ Raíz/Config** | **1** |
| **Apple ↔ Raíz/Config** | **1** |
| **Linux ↔ Raíz/Config** | **1** |
| **Raíz/Config ↔ Windows** | **1** |

## Objetivo principal del proyecto

De acuerdo con `AGENTS.md`:
1. Reemplazar los binarios/dependencias heredadas de `scrcpy` usando la captura propia de **LINK Control** (`MediaProjection` / `MediaCodec`).
2. Preservar video, audio y control tanto por **USB** como por **LAN**.
3. Conservar el comportamiento de gamepad de **ExInEngine** (actualmente apoyado en UHID del lado shell).
4. Mantener los avisos de licencias de terceros mientras exista código derivado (por ejemplo, partes del relay derivadas de Gnirehtet).

## Siguientes lecturas
- [Windows (WPF)](windows.md) · [Linux (Avalonia)](linux.md) · [Android (LINK Control)](android.md) · [Rust Core y Relays](rust.md) · [Glosario](glosario.md)
