# Glosario en español — NOVORA-LINK

[← Volver al índice](index.md)

Diccionario rápido de los motores, componentes, protocolos y conceptos de Graphify que aparecen en esta wiki.

## A–E
- **ADB (`Android Debug Bridge`)**: herramienta que comunica la PC con el teléfono Android por USB o Wi-Fi para descubrir dispositivos, instalar `LINK Control` o abrir canales de control.
- **AMF / NVDEC / VAAPI**: aceleración de decodificación de video por hardware para GPU AMD (`AMF`), NVIDIA (`NVDEC` / `cuda`) e Intel/AMD en Linux (`VAAPI`).
- **AST (`Abstract Syntax Tree`)**: análisis estructural directo del código fuente. Permite a Graphify extraer clases, funciones y dependencias sin usar LLM (`0` tokens).
- **Avalonia**: framework de interfaz de usuario multiplataforma usado en el cliente Linux (`src/LINUX/`).
- **Betweenness Centrality (centralidad de intermediación)**: métrica que mide cuánto actúa un nodo como puente entre distintas partes del sistema. `NLUIWindowMain` lidera con `0.189`.
- **Cohesión**: valor numérico que indica qué tan conectados están los nodos dentro de una comunidad (más bajo = módulo amplio o mezclado).
- **Comunidad (Graphify)**: grupo de nodos fuertemente relacionados entre sí detectado automáticamente. El grafo actual tiene **443 comunidades**.
- **Durable Object (`RelayRoom`)**: objeto con estado persistente de Cloudflare que agrupa cada sala de `novora-relay` por su código de conexión (`/host` y `/peer`).
- **ExInEngine**: motor de entrada extendida y gamepad de NOVORA-LINK (calibración de sticks, perfiles de juego y traducción de mandos; actualmente mantiene compatibilidad con ruta UHID).

## F–M
- **FFmpeg**: biblioteca/utilidad multimedia usada para decodificación, audio y streaming.
- **`files_v2`**: protocolo/sistema actualizado de transferencia e intercambio de archivos entre PC y teléfono (presente en `src/ANDROID`, `src/LINUX`, `src/WINDOWS` y `src/RUST`).
- **Gnirehtet**: proyecto de relay inverso de red del que derivan partes históricas del relay nativo de LinkEngine (sus avisos de licencia deben conservarse mientras ese código siga presente).
- **God Node (nodo dios)**: símbolo o clase con muchísimas conexiones que concentra arquitectura (por ejemplo, `NLUIWindowMain` con `480` o `MainWindow` con `305`).
- **Hub**: nodo principal que conecta muchos otros elementos dentro de su comunidad o módulo.
- **INFERRED / EXTRACTED / AMBIGUOUS**: nivel de confianza de un enlace en Graphify:
  - **EXTRACTED (92%)**: encontrado explícitamente en el código fuente (AST).
  - **INFERRED (8%)**: deducido de llamadas/nombres relacionados (con confianza promedio `0.85`).
  - **AMBIGUOUS (0%)**: relación incierta o sin confirmar.
- **LAN / USB**: modos de conexión local directa entre el teléfono Android y la PC (cable USB o red Wi-Fi/Ethernet privada).
- **LINK Control**: aplicación Android compañera de NOVORA-LINK (`src/ANDROID/`). Captura pantalla/audio y recibe control remoto desde la PC.
- **LinkEngine**: motor de enlace, túnel de red/VPN y recuperación de sesión entre PC y teléfono.
- **MediaCodec / MediaProjection**: APIs nativas de Android usadas por `LINK Control` para capturar la pantalla y codificar video por hardware sin depender de `scrcpy`.

## N–Z
- **NOVORA-LINK**: aplicación principal multiplataforma que une `VisionEngine`, `LinkEngine`, `ExInEngine`, `LINK Control` y el relay remoto.
- **`novora-relay`**: Worker de Cloudflare desplegado en `https://novora-relay.aroonvaldes.workers.dev` que actúa como puente WebSocket binario entre un host y un par cuando no comparten LAN/USB.
- **Partial class (`NLUIWindowMain`)**: característica de C# que divide una sola clase en varios archivos `.cs` (`VisionEngine`, `Streaming`, `AndroidControl`, etc.).
- **SDL**: biblioteca multimedia usada en Linux para ventana, renderizado de video, entrada y audio (`LinuxSdlVideoRenderer`, `LinuxSdlAudioPlayer`, `ExInSdl`).
- **UHID**: interfaz de kernel en Linux/Android que permite crear dispositivos de entrada/gamepad virtuales.
- **VisionEngine**: motor de captura, transporte, decodificación, renderizado, grabación e intercambio multimedia entre Android y PC.
- **WPF (`Windows Presentation Foundation`)**: framework de interfaz de usuario usado en el cliente Windows (`src/WINDOWS/`).
