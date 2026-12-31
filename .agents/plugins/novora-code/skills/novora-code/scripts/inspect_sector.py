#!/usr/bin/env python3
"""Inventario de solo lectura de un sector: archivos, líneas y puntos a revisar."""
import json, re, sys
from pathlib import Path

SECTORES = json.loads((Path(__file__).parent / "sectors.json").read_text(encoding="utf-8"))
EXT = {".cs", ".xaml", ".rs", ".axaml", ".ts", ".xml", ".ps1", ".sh", ".py"}
SKIP = {"bin", "obj", "target", "node_modules"}
PATRONES = {
    "sondeo/espera": r"Thread\.Sleep|Task\.Delay|request_repaint_after|time::interval|thread::sleep",
    "catch vacío": r"catch\s*(\([^)]*\))?\s*\{\s*\}",
    "pendiente": r"\b(TODO|FIXME|HACK)\b|todo!\(|unimplemented!\(",
    "unwrap/expect (Rust)": r"\.unwrap\(\)|\.expect\(",
    "unsafe (Rust)": r"\bunsafe\s*(\{|fn)",
}

def archivos(raiz, ruta):
    bases = raiz.glob(ruta) if "*" in ruta else [raiz / ruta]
    for base in bases:
        lista = [base] if base.is_file() else base.rglob("*")
        for f in lista:
            if f.is_file() and f.suffix in EXT and not SKIP & set(f.relative_to(raiz).parts):
                yield f

def inspeccionar(clave, raiz):
    s = SECTORES[clave]
    print(f"\n## {s['nombre']} ({clave})")
    vistos, hits = set(), {k: [] for k in PATRONES}
    for ruta in s["rutas"]:
        fs = sorted(set(archivos(raiz, ruta)))
        print(f"  {ruta}: " + (f"{len(fs)} archivos" if fs else "SIN ARCHIVOS (revisar sectors.json)"))
        vistos.update(fs)
    lineas = 0
    for f in sorted(vistos):
        texto = f.read_text(encoding="utf-8", errors="replace")
        lineas += texto.count("\n")
        for nombre, patron in PATRONES.items():
            if "Rust" in nombre and f.suffix != ".rs":
                continue
            for m in re.finditer(patron, texto):
                hits[nombre].append(f"{f.relative_to(raiz).as_posix()}:{texto.count(chr(10), 0, m.start()) + 1}")
    print(f"  TOTAL: {len(vistos)} archivos, {lineas} líneas")
    for nombre, lista in hits.items():
        if lista:
            print(f"  A revisar, {nombre}: {len(lista)} (primeros: {', '.join(lista[:5])})")

def main():
    opciones = list(SECTORES) + ["TODOS"]
    if len(sys.argv) < 2 or sys.argv[1] not in opciones:
        sys.exit(f"Uso: inspect_sector.py <{'|'.join(opciones)}> [ruta_repo]")
    raiz = Path(sys.argv[2] if len(sys.argv) > 2 else ".").resolve()
    if not (raiz / "src").is_dir():
        sys.exit(f"No parece la raíz de NOVORA-LINK: {raiz}")
    for c in (SECTORES if sys.argv[1] == "TODOS" else [sys.argv[1]]):
        inspeccionar(c, raiz)
    print("\nSon coincidencias de texto, no errores confirmados: verificar cada una.")

if __name__ == "__main__":
    main()
