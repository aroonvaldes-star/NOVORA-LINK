# NOVORA-CODE

Plugin para trabajar en NOVORA-LINK con cualquier IA: 7 sectores × 5 roles (35 agentes), bitácora compartida y soporte Rust.

## Cómo lo encuentra cada IA
| IA | Por dónde entra |
| :--- | :--- |
| Antigravity | `.agents/plugins/novora-code/` |
| Claude Code | `.claude/agents/`, `.claude/skills/`, `CLAUDE.md` → `AGENTS.md` |
| Codex, Cursor, Copilot, Gemini CLI | `AGENTS.md` y `.agents/skills/` |
| Otra IA con acceso al repo | Pídele: "Lee AGENTS.md y usa NOVORA-CODE" |

Un chat web sin acceso al repositorio no lo ve: hay que adjuntarle los archivos.

## Instalación global (una vez por PC)
Desde la raíz del repositorio:

```bash
python .agents/plugins/novora-code/skills/novora-code/scripts/install_global.py
```
Vuelve a ejecutarlo después de actualizar el plugin. No borra: respalda lo que reemplaza.

## Uso
- "Usa novora-code para auditar Rust, solo lectura, con reporte final."
- "Activa al Director de LinkEngine."

```bash
python .agents/plugins/novora-code/skills/novora-code/scripts/bitacora.py tablero
bash .agents/plugins/novora-code/skills/novora-code/scripts/inspect_sector.sh TODOS
```

Requiere Python 3.8 o posterior (en Windows, `python`; en Linux puede ser `python3`).

## Mantenimiento
Edita `skills/` o `scripts/sectors.json` y ejecuta `python .../scripts/sync_adapters.py`.
