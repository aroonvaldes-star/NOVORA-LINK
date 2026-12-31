---
name: novora-code
description: Organiza auditorías y cambios en NOVORA-LINK por 7 sectores (VE, ExIn, LE, Funciones, UX/UI, REC/LIVE, Rust) y 5 roles, con bitácora compartida. Usar en cualquier tarea de código del proyecto que cruce archivos o motores.
---

# NOVORA-CODE

Antes de actuar lee `AGENTS.md` de la raíz; si algo aquí lo contradice, manda `AGENTS.md`.
Las rutas de este plugin son relativas a la raíz del repositorio.

## Flujo
1. **Estado**: `python .agents/plugins/novora-code/skills/novora-code/scripts/bitacora.py tablero` y `git status`.
2. **Referencias**: DEV_LOCAL (checkout activo), REPOSITORIO (rama `UNIVERSAL`, `git log`, `git diff`) y GRAPHIPY (`graphify query`, antes de buscar a mano).
3. **Sector**: elige según `references/novora-link-sectors.md`. Inventario: `python .agents/plugins/novora-code/skills/novora-code/scripts/inspect_sector.py <SECTOR>`.
4. **Roles**: Director, Auditor, Ingeniero, Co-1, Co-2 (`references/hierarchy.md`). Sin subagentes, asume los roles en orden.
5. **Antes de editar**: `python .agents/plugins/novora-code/skills/novora-code/scripts/bitacora.py bloquear --agente <id> --sector <S> <rutas>`.
6. **Cross-motor**: si toca 2 o más sectores, escribe un Plan Conjunto y abre un handoff.
7. **Cierre**: verificar, agregar a la bitácora, liberar bloqueos y entregar el Reporte Final (`references/report-templates.md`).

No hagas commit, push ni instalación en el teléfono sin que el usuario lo pida en esa sesión.
