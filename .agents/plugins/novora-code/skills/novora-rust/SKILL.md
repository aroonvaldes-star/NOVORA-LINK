---
name: novora-rust
description: "Trabajo en el código Rust de NOVORA-LINK (src/RUST, LinkRelay, NovoraRelay): compilación, clippy, pruebas y paridad con C#."
---

# Rust

## Crates
- `src/RUST/Cargo.toml`: escritorio universal (egui, tokio, rustls)
- `src/LINUX/LinkRelay/Cargo.toml`
- `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/Cargo.toml`

No hay workspace en la raíz: usa siempre `--manifest-path`.

## Verificación por crate
```bash
cargo fmt --manifest-path <Cargo.toml> --check
cargo clippy --manifest-path <Cargo.toml> --all-targets --locked
cargo test --manifest-path <Cargo.toml> --locked
```
Sin `cargo`, escribe en la bitácora "no compilado". Una revisión estática no es una verificación.

## Reglas
- Lee `.agents/builder-memory/lessons/rust.md` y `cross-platform.md` antes de editar.
- Eventos en lugar de sondeo; nada de `unwrap` en `Drop`; cortar texto en límites de carácter.
- Los dos relays son copias paralelas: un arreglo en uno se revisa en el otro.
- Si cambias el protocolo o el contrato control-v1, abre handoff a Funciones y LE y ejecuta `node tests/Common/verify-control-v1-contract.mjs`.

Contexto común: `.agents/plugins/novora-code/skills/novora-code/SKILL.md` y sus `references/`.
Bitácora y bloqueos: `references/bitacoras.md`.

Antes de `cargo test` en `src/RUST`, compila el relay en release o falla `resolves_built_link_relay_binary`:
`cargo build --release --locked --manifest-path src/LINUX/LinkRelay/Cargo.toml` (en Windows, el de NovoraRelay).
