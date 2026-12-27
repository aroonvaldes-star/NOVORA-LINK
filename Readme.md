# NOVORA-LINK — Rama `LINUX` (Avalonia)

**Portal oficial:** [novora-link.aroonvaldes.workers.dev](https://novora-link.aroonvaldes.workers.dev/) · **Wiki Linux (ES):** [Wiki/Linux](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Linux) · **Glosario:** [Wiki/Glosario](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario) · **Relay Cloudflare:** [Estado `/health`](https://novora-relay.aroonvaldes.workers.dev/health)

> **Actualizado al 27 de diciembre de 2026** (base `0aed54dc`). Esta rama contiene **el cliente Linux (`src/LINUX`)**, el relay compartido (`src/RELAY`) y los archivos comunes del repositorio.

## Qué incluye esta rama

| Campo | Detalle |
| :--- | :--- |
| **Versión declarada** | `1.4.0` |
| **Stack** | **Avalonia UI** (.NET / C#), **FFmpeg** (`CUDA`/`VAAPI`/`QSV`/`Vulkan`/`AMF`), **SDL3** |
| **Carpetas principales** | `src/LINUX/`, `src/RELAY/` |
| **Tamaño en grafo (Graphify)** | **2,178 nodos** · `288` enlaces con Windows · `166` con Tests |

## Módulos principales (`src/LINUX/`)

* **`VisionEngine` (`697` nodos):** captura, decodificación FFmpeg y renderizado de baja latencia (`LinuxSdlVideoRenderer`).
* **`Control` (`457` nodos):** host/servidor de control LAN y USB con canales TLS autenticados (`LinuxAutoConnector`, `LinuxControlServer`).
* **`LinkRelay` (`208` nodos):** soporte de enlace y túnel de red.
* **`ExInEngine` (`186` nodos) / `ExIn` (`67`):** gestión y calibración de mandos/gamepads.
* **`UI / Main` (`184` nodos):** `MainWindow` (305 enlaces), temas `Light`/`Dark` y video de inicio.
* **`Files` (`173` nodos):** transferencia e intercambio de archivos.
* **`Streaming` (`146` nodos):** composición, grabación y salida audiovisual.

> Consulta el detalle en [Wiki/Linux](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Linux).

## Compilación rápida

```bash
dotnet build src/LINUX/NOVORA.Linux.csproj -c Release
```

---

## Documentación y recursos

* **Wiki oficial (ES):** [https://github.com/aroonvaldes-star/NOVORA-LINK/wiki](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki)
* **Glosario A–Z:** [https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario)
* **Arquitectura completa (`UNIVERSAL`):** [https://github.com/aroonvaldes-star/NOVORA-LINK/tree/UNIVERSAL](https://github.com/aroonvaldes-star/NOVORA-LINK/tree/UNIVERSAL)
* **Relay remoto (Cloudflare):** [`novora-relay.aroonvaldes.workers.dev/health`](https://novora-relay.aroonvaldes.workers.dev/health)
* **Ramas del repositorio:** `UNIVERSAL` · `WINDOWS` · `LINUX` · `LINK-CONTROL` · `RUST` · `APPLE`

![Grafo de Conocimiento NOVORA-LINK](https://raw.githubusercontent.com/aroonvaldes-star/NOVORA-LINK/UNIVERSAL/graphify-out/novora-link-social-16x9.png)

## Licencia

Distribuido bajo **NOVORA-LINK PROPRIETARY LICENSE (NLPL) v1.1**. Consulta [`LICENSE`](LICENSE), [`LICENSE.en.md`](LICENSE.en.md), [`NOTICE`](NOTICE), [`PRIVACY.md`](PRIVACY.md) y [`Legal/NLLegalThirdPartyNotices.md`](Legal/NLLegalThirdPartyNotices.md).
