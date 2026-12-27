# LINK Control — Rama `LINK-CONTROL` (Android + Apple)

**Portal oficial:** [novora-link.aroonvaldes.workers.dev](https://novora-link.aroonvaldes.workers.dev/) · **Wiki Android (ES):** [Wiki/Android](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Android) · **Glosario:** [Wiki/Glosario](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario) · **Relay Cloudflare:** [Estado `/health`](https://novora-relay.aroonvaldes.workers.dev/health)

> **Actualizado al 27 de diciembre de 2026** (base `0aed54dc`). Esta rama contiene la aplicación compañera **`src/ANDROID` (`LINK Control`)**, el puente **`src/APPLE`**, el relay compartido (`src/RELAY`) y los archivos comunes del repositorio.

## Qué incluye esta rama

| Campo | Detalle |
| :--- | :--- |
| **Versión Android** | `1.4.139` (`versionCode 139`, **Android 11 / API 30+**) |
| **Stack** | .NET Android (C#), `MediaProjection` / `MediaCodec`, Accesibilidad, `VpnService` |
| **Carpetas principales** | `src/ANDROID/`, `src/APPLE/`, `src/RELAY/` |
| **Tamaño en grafo (Graphify)** | **765 nodos** Android + **12** Apple · `263` enlaces con Windows · `6` con Linux |

## Módulos principales (`src/ANDROID/`)

* **`AndroidUI` (`324` nodos):** `NLAndroidUIActivity` (`207` enlaces), flujo de bienvenida, selección USB/LAN, controles por motor y configuración de permisos (`CONFIG`).
* **`AndroidVideo` (`199` nodos):** captura de pantalla y audio propia (`MediaProjection` / `MediaCodec`) para reemplazar dependencias heredadas de `scrcpy`.
* **`AndroidService` (`163` nodos):** servicio de control, transferencia de archivos V2 en segundo plano y sesión con PC.
* **`AndroidStorage` (`40` nodos):** gestión de carpeta `NOVORA` e intercambio de archivos.
* **`Vpn` / `Core`:** túnel de red para LinkEngine (`NLAndroidVpnService.cs`).

> Consulta el detalle en [Wiki/Android](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Android).

## Compilación rápida

```bash
dotnet build src/ANDROID/NLProjectAndroid.csproj -c Release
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
