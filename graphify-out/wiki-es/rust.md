# Núcleo Rust y Relays

[← Volver al índice](index.md)

- **Carpeta:** `src/RUST/`
- **Total en el grafo:** **533 nodos**.
- **Estado:** incluye las fases 1–6 integradas en el commit `0aed54dc` (`ui`, `vision_engine`, `state`, `control`, `files_v2`, `link_engine`, `streaming`, `theme`, `adb`, `platform`).

## Distribución por módulo

| Módulo | Nodos |
| --- | ---: |
| `ui` | **85** |
| `vision_engine` | **68** |
| `state` | **46** |
| `control` | **43** |
| `files_v2` | **41** |
| `link_engine` | **39** |
| `streaming` | **39** |
| `layout` | **30** |
| `exin` | **29** |
| `integration` | **21** |
| `vision` | **21** |
| `adb` | **19** |
| `platform` | **15** |
| `obs_ws` | **11** |
| `storage` | **9** |
| `scripts` | **7** |
| `theme` | **6** |
| `main` | **3** |

## Nodos principales (hubs)

| Símbolo / Hub | Conexiones | Archivo |
| --- | ---: | --- |
| `AppState` | 99 | `src/RUST/src/state.rs` |
| `vision_engine.rs` | 70 | `src/RUST/src/vision_engine.rs` |
| `control.rs` | 67 | `src/RUST/src/control.rs` |
| `cards.rs` | 63 | `src/RUST/src/ui/cards.rs` |
| `ThemePalette` | 58 | `src/RUST/src/theme.rs` |
| `link_engine.rs` | 56 | `src/RUST/src/link_engine.rs` |
| `mod.rs` | 46 | `src/RUST/src/ui/mod.rs` |
| `streaming.rs` | 46 | `src/RUST/src/streaming.rs` |
| `state.rs` | 43 | `src/RUST/src/state.rs` |
| `render_card_contents()` | 39 | `src/RUST/src/ui/cards.rs` |

## Alertas de arquitectura detectadas por Graphify
- **2 ciclos de importación en `src/RUST/`:**
  1. `src/RUST/src/control.rs` ↔ `src/RUST/src/link_engine.rs`
  2. `src/RUST/src/control.rs` ↔ `src/RUST/src/vision_engine.rs`
- **Conexiones inferidas relevantes:** `streaming.rs`, `vision_engine.rs` y `vision.rs` reutilizan `tokio_command_no_window()` en `platform.rs` para lanzar procesos (`ffmpeg` / audio / sondas) sin abrir ventanas de consola.

> Ver también: [Cloudflare Relay](relay-cloudflare.md) · [Arquitectura general](arquitectura.md) · [Glosario](glosario.md)
