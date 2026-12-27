# NOVORA-LINK — Rama `WINDOWS` (WPF / WinForms)

**Portal oficial:** [novora-link.aroonvaldes.workers.dev](https://novora-link.aroonvaldes.workers.dev/) · **Wiki Windows (ES):** [Wiki/Windows](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Windows) · **Glosario:** [Wiki/Glosario](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario) · **Relay Cloudflare:** [Estado `/health`](https://novora-relay.aroonvaldes.workers.dev/health)

> **Actualizado al 27 de diciembre de 2026** (base `0aed54dc`). Esta rama contiene **el cliente Windows (`src/WINDOWS`)**, el relay compartido (`src/RELAY`) y los archivos comunes del repositorio.

## Qué incluye esta rama

| Campo | Detalle |
| :--- | :--- |
| **Versión declarada** | `1.4.0` |
| **Stack** | **WPF / WinForms** (.NET / C#), **FFmpeg**, **Inno Setup** (`Installer/NOVORA.Installer.iss`) |
| **Carpetas principales** | `src/WINDOWS/`, `src/RELAY/` |
| **Tamaño en grafo (Graphify)** | **5,341 nodos** · `288` enlaces con Linux · `263` con Android · `234` con Tests |

## Módulos principales (`src/WINDOWS/`)

* **`VisionEngine` (`1,690` nodos):** transporte, decodificación (`VEVideoDecoder`), renderizado, grabación e intercambio multimedia.
* **`UI` (`835` nodos):** `NLUIWindowMain` (**480** enlaces en archivos parciales que orquestan VisionEngine, Streaming, Android Control y red experimental).
* **`LinkEngine` (`722` nodos):** enlace USB/LAN, `LETransportManager` y recuperación de sesión.
* **`Control` (`642` nodos):** protocolo, confianza/emparejamiento y coordinación con `LINK Control`.
* **`ExInEngine` (`473` nodos):** gestión y calibración de mandos (`ExInManager`, `ExInSdl`).
* **`Service` (`305`) · `Streaming` (`258`) · `Model` (`89`) · `Network` (`79`) · `NVIDIA` (`47`).**

> Consulta el detalle en [Wiki/Windows](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Windows).

## Solución principal

Abre `NOVORA.sln` o compila con:

```powershell
dotnet build src/WINDOWS/NLProjectDesktop.csproj -c Release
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
