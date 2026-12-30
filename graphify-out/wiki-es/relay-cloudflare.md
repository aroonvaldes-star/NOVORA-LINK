# Cloudflare Relay (`novora-relay`)

[← Volver al índice](index.md)

- **Carpeta:** `src/RELAY/`
- **Total en el grafo:** **37 nodos** (`src/index.ts`, `wrangler.jsonc`, `package.json`, `package-lock.json`).
- **URL desplegada:** `https://novora-relay.aroonvaldes.workers.dev`
- **Actualización de seguridad (2026-12-30):** rechazo `403` para cabeceras `Origin` de navegador, rate-limit por IP (`30 req/min`, `429 Retry-After`), autenticación opcional `env.RELAY_AUTH_TOKEN` (`401`, comparación en tiempo constante) y `404` estricto en rutas desconocidas.

## Cómo funciona

| Ruta | Método / Protocolo | Función |
| --- | --- | --- |
| `/health` | HTTP `GET` | Devuelve `{"ok":true,"service":"novora-relay"}` (`HTTP 200`). |
| `/host?code=<CÓDIGO>` | WebSocket | Registra el PC/host en la sala `RelayRoom`. Soporta `X-Novora-Host-Secret` para reemplazo seguro en tiempo constante. |
| `/peer?code=<CÓDIGO>` | WebSocket | Conecta el par remoto a la misma sala si ya existe un host activo; el servidor emite `__NOVORA_PEER_JOINED__` al host. |

## Reglas de seguridad y limpieza (`RelayRoom` Durable Object)
- Rechaza cabeceras `Origin` (`403`), aplica rate-limit por IP (`30 req/min`, `429`), devuelve `404` en rutas fuera de `/health`, `/host` y `/peer`, y soporta `env.RELAY_AUTH_TOKEN` (`Authorization: Bearer` o `X-Novora-Relay-Token`, `401`).
- Solo reenvía **frames binarios** (máx. **4 MiB**); ignora mensajes de texto para evitar suplantación de señales internas.
- TTL de host sin par: **5 minutos**; TTL de sesión emparejada inactiva: **30 minutos** (mediante `alarm()`).
- Si se desconecta un extremo o falla el envío, cierra limpiamente el extremo opuesto y cancela la alarma si la sala queda vacía.

## Recomendaciones pendientes
- Activar `observability.enabled` y `observability.traces.enabled` en `src/RELAY/wrangler.jsonc`.
- Revisar y actualizar `compatibility_date` (actualmente `"2026-01-01"`).
- Probar una sesión WebSocket real `/host` + `/peer` (hasta ahora solo se verificó `/health`).

> Ver también: [Arquitectura general](arquitectura.md) · [Android (LINK Control)](android.md) · [Glosario](glosario.md)
