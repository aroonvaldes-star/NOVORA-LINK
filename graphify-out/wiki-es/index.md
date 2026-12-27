# Wiki Simple — NOVORA-LINK

> Guía clara y en español de la arquitectura de **NOVORA-LINK**, generada directamente del grafo de conocimiento (`graphify`, commit `0aed54dc`, actualizado el **2026-12-27**).

## Resumen en cifras

| Métrica | Valor |
| --- | ---: |
| **Nodos totales** | **11,063** |
| **Enlaces totales** | **28,333** |
| **Comunidades detectadas** | **443** |
| **Relaciones directas (AST)** | **92% EXTRACTED** · 8% INFERRED |
| **Costo LLM del grafo** | `0` tokens (AST puro) |

## Mapa de navegación

| Página | Contenido |
| --- | --- |
| [Arquitectura general](arquitectura.md) | Diagrama entre plataformas y tabla real de puentes (`WIN ↔ LNX`, `WIN ↔ AND`, etc.) |
| [Windows (WPF)](windows.md) | **5,341 nodos** — `VisionEngine`, `UI`, `LinkEngine`, `Control`, `ExInEngine`, `Streaming` |
| [Linux (Avalonia)](linux.md) | **2,178 nodos** — `MainWindow`, renderizado SDL, `VisionEngine`, `LinkRelay`, `Files` |
| [Android (LINK Control)](android.md) | **765 nodos** — captura `MediaProjection`/`MediaCodec`, servicio, VPN y accesibilidad |
| [Rust Core y Relays](rust.md) | **533 nodos** — módulos Rust, `files_v2`, `LinkRelay`, `NovoraRelay` y ciclos detectados |
| [Cloudflare Relay](relay-cloudflare.md) | **37 nodos** — Worker `novora-relay`, Durable Object `RelayRoom` y despliegue activo |
| [Pruebas, Instalador, Apple y Scripts](pruebas-y-build.md) | **210** pruebas · **45** instalador · **12** Apple · **777** scripts/config |
| [Glosario en español](glosario.md) | Definiciones rápidas de todos los motores, términos técnicos y métricas de Graphify |

## Gráficos y recursos visuales

- [Grafo social 16:9 (PNG)](../novora-link-social-16x9.png) — ideal para X, LinkedIn, YouTube o README
- [Grafo social 4:5 (PNG)](../novora-link-social-4x5.png) — ideal para Instagram, Threads o móvil
- [Grafo social interactivo (HTML)](../novora-link-social-16x9.html) — pasa el cursor sobre cualquier módulo para aislar sus conexiones
- [Grafo completo Graphify (HTML)](../graph.html) — vista agregada por las 443 comunidades
- [Wiki técnica completa (453 artículos)](../wiki/index.md) — índice exhaustivo generado por `graphify export wiki`
