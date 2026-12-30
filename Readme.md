# NOVORA-LINK 1.4

**Portal oficial:** [novora-link.aroonvaldes.workers.dev](https://novora-link.aroonvaldes.workers.dev/) · **Repositorio:** [aroonvaldes-star/NOVORA-LINK](https://github.com/aroonvaldes-star/NOVORA-LINK) · **Wiki y Glosario (ES):** [Wiki de GitHub](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki) · **Relay Cloudflare:** [novora-relay.aroonvaldes.workers.dev](https://novora-relay.aroonvaldes.workers.dev/health)

> **Estado de documentación:** Actualizado al **30 de diciembre de 2026** sobre el árbol `Dev_Local` (rama `UNIVERSAL`), incluyendo el cliente Windows con captura nativa de audio WASAPI (`NLWindowsAudioCapture`), el cliente Linux (`src/LINUX`), el núcleo Rust (`src/RUST`), el contrato universal `control-v1`, el endurecimiento de seguridad del relay Cloudflare (`src/RELAY`), el cierre de hallazgos Waves 1–5 en las 5 plataformas, la Wiki en español y el paquete Android `versionCode 140` / `versionName 1.4.140` (**Android 11 / API 30 o superior**).

![Grafo de Conocimiento NOVORA-LINK](graphify-out/novora-link-social-16x9.png)

> **Arquitectura medida con Graphify (`0aed54dc`):** `11,063` nodos · `28,333` enlaces · `443` comunidades (`92%` AST) · Ver [Wiki en español](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki) · [Glosario A–Z](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario) · [Grafo interactivo](graphify-out/novora-link-social-16x9.html) · [Versión 4:5 (móvil)](graphify-out/novora-link-social-4x5.png)

---

## Descripción técnica y acciones de la interfaz

NOVORA-LINK conecta un teléfono Android con una computadora de escritorio para mostrar su pantalla, transmitir audio, transportar datos y permitir la interacción autorizada mediante **USB** o **red local (LAN)**. La arquitectura divide sus responsabilidades en tres motores independientes:

* **VisionEngine (VE):** captura, transmisión, decodificación y presentación de video y audio, además de control de puntero/teclado, portapapeles, capturas y grabación.
* **LinkEngine (LE):** administración del enlace físico/local Android-PC (USB/LAN), emparejamiento de confianza y ruta separada de Internet mediante VPN.
* **Experience Input Engine (ExInEngine):** gestión dedicada de mandos (gamepads), perfiles, modos y calibración en PC.

Cada resultado operativo depende del dispositivo físico, el transporte activo, los permisos concedidos por el sistema operativo y el estado real de la sesión.

### Versiones y Plataformas

| Componente | Repositorio / Ruta | Versión declarada | Tecnología y estado actual |
| :--- | :--- | :--- | :--- |
| **Cliente Windows** | `aroonvaldes-star/NOVORA-LINK` (rama `WINDOWS`, `src/WINDOWS`) | `1.4.0` | Aplicación de escritorio en **WPF / WinForms** (.NET / C#) con instalador empaquetado mediante **Inno Setup** (`Installer/NOVORA.Installer.iss`). |
| **Cliente Linux** | `aroonvaldes-star/NOVORA-LINK` (rama `LINUX`, `src/LINUX`) | `1.4.0` | Aplicación **Avalonia UI** independiente con temas `Light`/`Dark`, video de inicio, control LAN/USB, VisionEngine por USB y LAN nativa con canales **TLS autenticados**, **FFmpeg** (aceleración `CUDA`/`VAAPI`/`QSV`/`Vulkan`/`AMF`), **SDL3**, **ExInEngine**, grabación e intercambio de archivos. |
| **LINK Control (Android)** | `aroonvaldes-star/NOVORA-LINK` (rama `LINK-CONTROL`, `src/ANDROID`) | `1.4.140` (`versionCode 140`, **Android 11 / API 30+**) | Aplicación nativa Android con flujo de bienvenida, selección USB/LAN, pantalla de control por motor, servicio VPN (`NLAndroidVpnService.cs`), gestión de almacenamiento (`NOVORA` / SAF), captura Android 14+ (`MediaProjection` + `TypeMicrophone`), sección de permisos en `CONFIG` y envío de archivos V2. |
| **Núcleo Rust y Relays** | `aroonvaldes-star/NOVORA-LINK` (rama `RUST`, `src/RUST`) | Fases 1–6 (`control-v1`) | Módulos en Rust (`ui`, `vision_engine`, `link_engine`, `control`, `files_v2`, `streaming`, `state`, `adb`, `platform`, `LinkRelay`, `NovoraRelay`) con contrato universal `control-v1`, escrituras atómicas de confianza y render optimizado. |
| **Relay Remoto (Cloudflare)** | `src/RELAY` (`novora-relay`) | `1.1.0` | Worker de Cloudflare con **Durable Object (`RelayRoom`)** para túnel WebSocket binario (`/host`, `/peer`, `/health`), filtro `Origin` (`403`), rate-limit por IP (`429`), soporte opcional `RELAY_AUTH_TOKEN` (`401`) y `404` estricto, desplegado en [`novora-relay.aroonvaldes.workers.dev`](https://novora-relay.aroonvaldes.workers.dev/health). |

> **Nota de verificación:** Los datos de código fuente aquí descritos no confirman por sí solos el rendimiento en dispositivos físicos sin pruebas reproducibles de extremo a extremo. Linux cuenta con paridad de motores (`LinkEngine`, `VisionEngine` y `ExInEngine`), aunque algunas opciones de sistema (Red experimental, QR y actualizaciones automáticas en Linux) siguen pendientes. En Windows existe una ruta compartida D3D11VA implementada en código (con transferencia NV12 a CPU y respaldo por software en FFmpeg), aún pendiente de verificación física y medición en GPUs Windows (NVIDIA, Intel, AMD) y en modo software.

### Funciones principales en la versión revisada

* **Pantalla y audio del teléfono en la PC:** LINK Control captura con autorización explícita de Android; VisionEngine recibe, decodifica y presenta la sesión por la ruta USB o LAN disponible.
* **Control desde la PC:** la ventana de VisionEngine envía acciones de puntero y teclado admitidas por el servicio de accesibilidad de Android. ExInEngine administra por separado los mandos en Windows y Linux.
* **Portapapeles de texto bidireccional:** permite copiar desde Android hacia Windows y enviar texto desde Windows al teléfono durante una sesión VisionEngine autorizada, operando por eventos sin consulta cíclica (*polling*).
* **Archivos y carpetas:** la PC puede enviar archivos, carpetas y paquetes APK mediante arrastrar y soltar o desde el portapapeles (`Ctrl+V`) hacia la carpeta `NOVORA` en Android. Para recibir la carpeta `NOVORA` en la PC, USB dispone de solicitud directa desde la computadora; por LAN el envío debe iniciarse desde Android.
* **Capturas y grabación en la PC:** la interfaz habilita estas acciones únicamente cuando el estado del video, el audio y el formato de la sesión cumplen los requisitos técnicos.
* **Privacidad y confianza:** el emparejamiento LAN verifica la identidad de la PC antes de persistir confianza, y el escudo **PrivacyVE** puede bloquear contenido audiovisual y operaciones de intercambio sin cerrar necesariamente la conexión.

---

## 1. VisionEngine (VE)

VisionEngine recibe la captura autorizada desde LINK Control y la presenta en el escritorio. La ruta Android utiliza `MediaProjection` y `MediaCodec`; el visor de escritorio decodifica y renderiza el flujo mediante **FFmpeg** y aceleración por hardware cuando está disponible y activa. El inicio de la captura requiere permiso explícito en el teléfono y una sesión compatible; una compilación exitosa o un estado de inicio no demuestran por sí solos video fluido en un dispositivo físico.

Los ajustes expuestos incluyen monitor de destino, perfil de VisionEngine, tasa de bits (bitrate), resolución, límite de FPS, presentación de ventana y salida de audio. Estos parámetros funcionan como solicitudes que se aplican según el estado y las capacidades confirmadas por la PC (algunos requieren iniciar o reiniciar el flujo de video), por lo que el FPS y la resolución efectivos pueden diferir de los valores solicitados.

En equipos con hardware NVIDIA compatible se detectan capacidades gráficas; sin embargo, la actividad de **NVDEC** se informa únicamente a partir del decodificador que procesa fotogramas reales en la sesión, y nunca por la mera presencia de una GPU, **NVENC** o **CUDA**.

**Acciones disponibles según estado y capacidad:**

* **Ver pantalla / Detener video (PC):** inicia la visualización o detiene la sesión activa; Android debe autorizar la captura cuando se solicite.
* **Iniciar / Detener VisionEngine (Android):** actualiza su disponibilidad según el estado publicado por la PC.
* **Configuración de VisionEngine (Android):** permite seleccionar ajustes publicados y guardarlos para solicitarlos a la PC.
* **Captura de pantalla y Grabar en PC:** se habilitan únicamente cuando la sesión y el formato cumplen sus requisitos (la grabación aplica restricciones adicionales de pista de video y audio).

**Propiedades reportadas:** dispositivo y transporte, estado de captura y sesión, resolución efectiva, FPS, tasa de bits, perfil, monitor y decodificador en uso. Todo dato ausente o caducado se muestra como **No disponible**.

---

## 2. LinkEngine (LE)

LinkEngine administra el enlace Android-PC mediante **USB** o **LAN** y las capacidades de transporte habilitadas en esa sesión. La ruta de acceso a Internet mediante **VPN** es arquitectónicamente independiente del túnel local Android-PC: una conexión o transferencia local exitosa no demuestra velocidad, continuidad ni baja latencia de Internet.

En Android, los controles de USB y LAN preparan la ruta correspondiente. El flujo LAN permite descubrir una PC en la red local, introducir un código de vinculación y recordar equipos autorizados tras confirmar su identidad. Al iniciar la ruta VPN de LinkEngine, Android puede solicitar el permiso correspondiente de sistema.

**Acciones visibles según estado:**

* **Conectar USB / Conectar LAN:** inicia el flujo de conexión e informa cualquier permiso o paso previo pendiente.
* **Buscar o vincular PC en LAN:** utiliza descubrimiento local o código y confirma la identidad del host antes de guardar confianza.
* **Iniciar / Detener LinkEngine:** depende de la sesión activa y de las capacidades publicadas por la PC; puede requerir tomar control de una sesión existente.
* **Desconectar y consultar estado:** cierra la sesión o despliega transporte activo, PC vinculada y errores observados.

**Propiedades reportadas:** PC vinculada, transporte, estado de confianza y estado de sesión. La latencia, pérdida de paquetes y tasas TX/RX sólo se muestran cuando existen mediciones reales, recientes y con origen identificado; en caso contrario se indican como **No disponible**. Aunque el código de escritorio incluye acciones de `SpeedTest` (`NLUIWindowMainLinkSpeedTest.cs`) y un monitor de sesión, su presencia no acredita mediciones válidas en dispositivo físico. Las métricas del túnel Android-PC y de Internet por VPN permanecen separadas.

---

## 3. Experience Input Engine (ExInEngine)

ExInEngine coordina en la PC las entradas de mando admitidas por la sesión Android, gestionando detección de periféricos, perfiles, asignación de controles, sensibilidad, modos y calibración en vivo (`SPEC-exin-live-calibration.md`). La detección de un mando en la PC no demuestra por sí sola que sus entradas lleguen al teléfono; esto requiere validación durante una sesión activa.

En Android, LINK Control presenta una tarjeta de ExInEngine dentro de la pantalla de motores con una acción que envía la solicitud `exin.start`.

**Acciones en Windows (sujetas a capacidad del mando y sesión):**

* **Probar entradas:** permite inspeccionar los reportes en tiempo real recibidos del mando conectado.
* **Modo Juego / UI:** alterna el modo operativo cuando el motor confirma soporte para el cambio.
* **Calibrar mando:** guía la calibración en la PC y guarda el perfil al completarse correctamente.
* **Reactivar control:** se habilita únicamente si el motor permite la recuperación en el estado actual.

**Propiedades reportadas:** identidad y estado del mando, `VID/PID` cuando existen, perfil aplicado, nivel de batería si está disponible, reportes y diagnóstico. Android muestra exclusivamente la telemetría recibida desde la PC sin inventar ni interpolar valores faltantes.

---

## 4. Portapapeles, archivos y privacidad

### Portapapeles
VisionEngine dispone de un canal de control para consultar o establecer texto en Android durante una sesión activa y autorizada:
* `Ctrl+C` solicita al teléfono copiar la selección enfocada y devuelve el texto a Windows.
* `Ctrl+V` lee el portapapeles de Windows y envía texto o URL para pegar en Android.
* Los cambios **Android -> PC** se procesan estrictamente como eventos, sin consulta continua al portapapeles del teléfono.
* El contenido copiado no se expone ni se registra en los mensajes de estado de la interfaz. Su funcionamiento depende del permiso de control, la capacidad publicada y la política de **PrivacyVE** (así como de las restricciones de la aplicación enfocada en Android).

### Archivos y carpetas
En la PC es posible arrastrar y soltar rutas sobre la zona **Archivos / Share** o sobre la ventana de VisionEngine. Asimismo, `Ctrl+V` detecta archivos, carpetas y paquetes `.apk` en el portapapeles del sistema y los encamina como transferencias binarias en lugar de texto plano.
* **Destino en Android:** carpeta `NOVORA`.
* **Recepción en PC:** por **USB** la PC puede solicitar directamente la descarga de la carpeta `NOVORA`; por **LAN** el envío debe iniciarse desde Android tras conceder acceso al almacenamiento.
* La interfaz reporta el resultado de cada operación y los totales de archivos completados (estos contadores no representan velocidad de red ni de Internet).

### PrivacyVE
El escudo **PrivacyVE** protege el contenido audiovisual y puede bloquear control remoto, mando, portapapeles o transferencia de archivos según su nivel de restricción sin derribar la sesión. Antes de ejecutar cualquier operación de copia, pegado o transferencia se revalida la política activa. La activación de PrivacyVE no garantiza el borrado de contenido previo almacenado en programas externos o en el historial del sistema operativo.

---

## 5. Criterios de interfaz y datos

1. **Claridad de estado en controles:** cada botón nombra la acción exacta que ejecutará en el estado actual, se deshabilita cuando dicha acción no es válida e informa el resultado tras ejecutarse.
2. **Guía ante requisitos faltantes:** si falta un permiso, un dispositivo o una capacidad del motor, la interfaz indica explícitamente qué paso se requiere.
3. **Confirmación de interrupciones:** toda acción que detenga o reinicie una sesión activa solicita confirmación cuando corresponde.
4. **Integridad de telemetría:** los indicadores distinguen entre dato confirmado, dato caducado y ausencia de datos (**No disponible**). Los ajustes elegidos por el usuario se tratan como solicitudes hasta que la PC confirma su aplicación efectiva. Las acciones rápidas no crean capacidades inexistentes en los motores.

---

## 6. Fiabilidad, auditoría y verificación pendiente

La fiabilidad del sistema se evalúa de forma desagregada por motor y por ruta: enlace USB/LAN, ruta VPN e Internet, video, audio y entradas. El diagnóstico requiere registrar la versión exacta instalada en PC y Android, el transporte activo, los permisos concedidos, el estado de cada motor y cualquier error observado.

* **Auditoría estática local (10 de octubre de 2026):** identificó riesgos técnicos pendientes de cierre en el componente *relay* de LinkEngine (`scripts/Build-LinkEngine-Relay.ps1`), el saludo `DATA LAN` y la recepción de archivos mediante `VE LAN`, además de dejar pendiente la validación de rendimiento y fiabilidad de extremo a extremo en un teléfono físico. Por ello, las metas de baja latencia, estabilidad bajo carga y recuperación automática se mantienen como objetivos sujetos a pruebas reproducibles.
* **Revisión de `Dev_Local` (4 de noviembre de 2026):** detectó discrepancias en las rutas de proyectos referenciadas por algunos *workflows* de `.github/workflows/` tras la reorganización de `src/` y que la carga del tema guardado (`Light`/`Dark`) aún no se aplica automáticamente al iniciar la aplicación. Consulta [el informe de revisión](docs/informes/2026-11-04-revision-dev-local.md) para revisar el alcance y los límites de dicha verificación.

---

---

## Documentación, Wiki y Ramas

* **Wiki oficial (en español):** [NOVORA-LINK Wiki](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki) — [Arquitectura](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Arquitectura) · [Windows](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Windows) · [Linux](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Linux) · [Android](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Android) · [Rust](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Rust) · [Cloudflare Relay](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Cloudflare-Relay) · [Glosario A–Z](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario).
* **Copia en repositorio:** [`graphify-out/wiki-es/index.md`](graphify-out/wiki-es/index.md) (versión simple en español) y [`graphify-out/wiki/index.md`](graphify-out/wiki/index.md) (índice técnico de 453 artículos).
* **Ramas activas:** `UNIVERSAL` (árbol completo por defecto), `WINDOWS`, `LINUX`, `LINK-CONTROL`, `RUST` y `APPLE`.

---

## 7. Licencia y avisos legales

NOVORA-LINK se distribuye bajo la **NOVORA-LINK PROPRIETARY LICENSE (NLPL) v1.1**. El código fuente puede descargarse, estudiarse y modificarse localmente; la redistribución de versiones modificadas y la explotación comercial requieren autorización escrita.

* [LICENSE](LICENSE) — licencia completa en español (versión prevalente).
* [LICENSE.en.md](LICENSE.en.md) — traducción de referencia al inglés.
* [NOTICE](NOTICE) — atribuciones y avisos de terceros.
* [PRIVACY.md](PRIVACY.md) — aviso de privacidad.
* [Legal/REVISION-LEGAL-2026-10.md](Legal/REVISION-LEGAL-2026-10.md) — fuentes legales revisadas y pendientes documentales antes de publicar.
* [SECURITY.md](SECURITY.md) — política de reporte de vulnerabilidades.
* [TRADEMARKS.md](TRADEMARKS.md) — uso de marcas e identidad visual.
* [CONTRIBUTING.md](CONTRIBUTING.md) — guía de contribuciones y licencia de aportes.
* [Legal/NLLegalThirdPartyNotices.md](Legal/NLLegalThirdPartyNotices.md) — inventario de componentes de terceros.
* [Legal/NLLegalEULA.txt](Legal/NLLegalEULA.txt) — contrato de usuario final (EULA).
* [Legal/LICENSES/](Legal/LICENSES/) — textos íntegros de licencias de terceros.

El instalador de Windows incluye el EULA, la licencia y la carpeta `Legal/` completa. Los componentes de terceros conservan sus respectivas licencias; consulte el inventario para el detalle de versiones y atribuciones.