# NOVORA-LINK — Rama `RUST` (Núcleo Rust y Relays)

**Portal oficial:** [novora-link.aroonvaldes.workers.dev](https://novora-link.aroonvaldes.workers.dev/) · **Wiki Rust (ES):** [Wiki/Rust](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Rust) · **Glosario:** [Wiki/Glosario](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Glosario) · **Relay Cloudflare:** [Estado `/health`](https://novora-relay.aroonvaldes.workers.dev/health)

> **Actualizado al 27 de diciembre de 2026** (base `0aed54dc`). Esta rama contiene **el núcleo en Rust (`src/RUST`, fases 1–6)**, el relay compartido (`src/RELAY`) y los archivos comunes del repositorio.

## Qué incluye esta rama

| Campo | Detalle |
| :--- | :--- |
| **Estado** | Fases **1–6** integradas (`0aed54dc`) |
| **Stack** | **Rust** (Cargo), Tokio, relays `LinkRelay` y `NovoraRelay` |
| **Carpetas principales** | `src/RUST/`, `src/RELAY/` |
| **Tamaño en grafo (Graphify)** | **533 nodos** Rust + **37** Cloudflare Relay |

## Módulos principales (`src/RUST/`)

* **`ui` (`85` nodos) · `theme`:** interfaz y tema en Rust.
* **`vision_engine` (`68` nodos) · `vision`:** captura, decodificación y pruebas de aceleración.
* **`state` (`46` nodos) · `control` (`43` nodos):** estado central y protocolo de control.
* **`files_v2` (`41` nodos):** intercambio de archivos V2.
* **`link_engine` (`39` nodos) · `streaming` (`39` nodos):** enlace, túnel y streaming.
* **`adb` · `platform` · `storage`:** helpers multiplataforma (`tokio_command_no_window()`, `ffmpeg_binary()`, `read_json()`).
* **Relays nativos:** `LinkRelay` y `NovoraRelay`.

## Notas de arquitectura (Graphify)

* Se detectaron **2 ciclos de importación** en `src/RUST/src/`:
  1. `control.rs` ↔ `link_engine.rs`
  2. `control.rs` ↔ `vision_engine.rs`

> Consulta el detalle en [Wiki/Rust](https://github.com/aroonvaldes-star/NOVORA-LINK/wiki/Rust).

## Compilación rápida

```bash
cd src/RUST && cargo build --release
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
