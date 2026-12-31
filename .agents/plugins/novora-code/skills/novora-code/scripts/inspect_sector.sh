#!/usr/bin/env bash
# Uso: inspect_sector.sh <VE|ExIn|LE|Funciones|UXUI|RECLIVE|Rust|TODOS> [ruta_repo]
PY=$(command -v python3 || command -v python) || { echo "Se necesita Python 3" >&2; exit 1; }
exec "$PY" "$(dirname "$0")/inspect_sector.py" "$@"
