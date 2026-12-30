# Handoffs entre Constructores y SO

Usa este archivo para coordinar cambios que afectan a más de un constructor o más de un sistema operativo (por ejemplo, cambios en Protocolo v2, tokens de tema, o handshake Android <-> PC).

Formato:
- `[OPEN | YYYY-MM-DD]` De `<source-builder>` para `<target-builder(s)>`: `<Detalle exacto>`
- Al completarse, cambiar a `[DONE | YYYY-MM-DD by <builder-id>]` sin borrar la línea.

---

- **[OPEN | 2026-12-30]** De `rust-core-builder` para `win-core-builder`, `linux-core-builder`, `android-service-builder`: `src/RELAY/src/index.ts` ahora soporta `env.RELAY_AUTH_TOKEN` opcional (`Authorization: Bearer <token>` o `X-Novora-Relay-Token`). Antes de activar esa variable en producción en Cloudflare Workers, actualizar los clientes WebSocket de Windows, Linux y Android para enviar el token.
