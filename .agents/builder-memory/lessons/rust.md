# Lecciones Aprendidas — Rust & Relay (`src/RUST`, `src/RELAY`)

- **[2026-12-30 | `seed`]** `Tokio + egui sin polling`: No bloquear hilos de Tokio ni usar `request_repaint_after` en bucle cerrado; despertar la UI solo cuando llegan eventos por canal.
