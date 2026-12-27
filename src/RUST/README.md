# NOVORA-LINK Universal (Rust · Linux & Windows)

Versión universal de escritorio de **NOVORA-LINK 1.4.13** escrita en **Rust** para **Linux** y **Windows** desde un único código base, implementando fielmente el formato UI/UX de `1.4.13.json` (UX-UI Studio).

## Características implementadas

- **UI/UX 1.4.13 fiel al diseño** (`assets/layout-1.4.13.json`):
  - Barras exactas (`brandH: 60`, `navH: 63`, `msgH: 24`), radio global `8px` (`ve-diag: 5px`), transición de pestañas `zoom` (`340ms`) y elevación `lift` al pasar el cursor.
  - Temas **Claro (Platinum Air)** (`#2443E6` / `#0F6B48`) y **Oscuro (Dark Carbon)** (`#35D7E9` / `#2ED192`) con tipografía **Montserrat** y logotipos embebidos.
  - **7 pestañas principales**: `LIVE / REC`, `ExIn - ENGINE`, `VISION-ENGINE`, `INICIO`, `LINK - ENGINE`, `FUNCIONES`, `CONFIGURACION`, más la vista `Rendimiento` y el **Modo Dinámico** compacto.
- **Subsistemas universales multiplataforma (Linux + Windows)**:
  - **ControlProtocol v1**: servidor TCP+TLS (`rustls` + `rcgen`, puertos `27215` LAN / `27214` USB), huella SHA-256 persistida y descubrimiento UDP LAN (`27216`, `NOVORA-CONTROL-DISCOVER/2`).
  - **ADB Bridge**: enumeración `adb devices -l`, preparación USB (`adb reverse tcp:27214` + `UsbBootstrapActivity`), telemetría Android en vivo (batería, temperatura, RAM, CPU, versión) y sincronización con `/sdcard/NOVORA`.
  - **ExInEngine**: lectura nativa de mando físico sin dependencias C (`/dev/input/js*` en Linux y `XInput` dinámico en Windows) + lienzo interactivo 60 FPS (gatillos L2/R2, joysticks L/R, D-Pad, A/B/X/Y, LB/RB) + perfiles de paletas P1–P4 en `exin.json`.
  - **VisionEngine**: protocolo de vídeo VE, perfiles de calidad y sondeo real de aceleración por hardware (`ffmpeg -hwaccels`: VAAPI/CUDA/QSV/Vulkan en Linux; D3D11VA/DXVA2/CUDA/QSV en Windows).
  - **LinkEngine / Streaming / Integración**: pruebas reales de conectividad PC, monitor verificable de 4 señales (FPS, bitrate, duración, salud), Drag & Drop de archivos y portapapeles real (`arboard`), y código QR nativo para LINK Control.

## Compilación

### Linux (nativo)
```bash
chmod +x src/UNIVERSAL/scripts/build-linux.sh
./src/UNIVERSAL/scripts/build-linux.sh
```

### Windows `.exe` (compilación cruzada desde Linux o nativa en Windows)
```bash
chmod +x src/UNIVERSAL/scripts/build-windows.sh
./src/UNIVERSAL/scripts/build-windows.sh
```
En Windows nativo con `cargo`:
```powershell
cd src\UNIVERSAL
cargo build --release
```
