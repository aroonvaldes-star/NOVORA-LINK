# Bitácoras

Todo vive en `.agents/builder-memory/` (compartido con los constructores que ya usan el repo).

| Archivo | Para qué |
| :--- | :--- |
| `bitacora.md` | Cambios verificados, en orden cronológico |
| `handoffs.md` | Pendientes entre sectores o sistemas (`OPEN` / `DONE`) |
| `locks.json` | Quién está editando qué |
| `lessons/<plataforma>.md` | Errores aprendidos que no deben repetirse |

`B=.agents/plugins/novora-code/skills/novora-code/scripts/bitacora.py`

```bash
python $B tablero
python $B ver -n 5 --buscar Rust
python $B bloquear --agente novora-rust-ingeniero --sector Rust src/RUST/src/control.rs
python $B agregar --agente ID --plataforma Rust --titulo "..." --archivos "..." --causa "..." --solucion "..." --verificacion "comando -> resultado" --impacto "Ninguno."
python $B handoff --de ID --para ID --detalle "..."
python $B cerrar --por ID --buscar "texto único del handoff"
python $B leccion --plataforma rust --autor ID --texto "..."
python $B liberar --agente ID
```

Reglas: la verificación dice lo que de verdad se ejecutó ("no verificado" es válido); no se borran entradas; no se escriben claves ni tokens.
Los bloqueos solo protegen a agentes que comparten el mismo checkout, y son de cooperación: no impiden escribir a quien no los consulte.
