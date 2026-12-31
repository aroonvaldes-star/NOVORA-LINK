#!/usr/bin/env python3
"""Instala NOVORA-CODE para el usuario actual (Antigravity, Claude Code, Codex, Cursor, Gemini CLI).

No borra nada: lo que ya existía con contenido distinto se mueve a ~/.novora-code-respaldos/.
"""
import filecmp, re, shutil, sys
from datetime import datetime
from pathlib import Path

PLUGIN = Path(__file__).resolve().parents[3]
HOME = Path.home()
COMPARTIDO = HOME / ".novora-code"
RESPALDO = HOME / ".novora-code-respaldos" / datetime.now().strftime("%Y%m%d-%H%M%S")
RELATIVA = ".agents/plugins/novora-code"

def iguales(a, b):
    if a.is_file() and b.is_file():
        return filecmp.cmp(a, b, shallow=False)
    if a.is_dir() and b.is_dir():
        d = filecmp.dircmp(a, b)
        return (not d.left_only and not d.right_only and not d.funny_files
                and all(filecmp.cmp(a / f, b / f, shallow=False) for f in d.common_files)
                and all(iguales(a / s, b / s) for s in d.common_dirs))
    return False

def colocar(nuevo, destino):
    destino.parent.mkdir(parents=True, exist_ok=True)
    if destino.exists():
        if iguales(nuevo, destino):
            return
        copia = RESPALDO / destino.relative_to(HOME)
        copia.parent.mkdir(parents=True, exist_ok=True)
        shutil.move(str(destino), str(copia))
    (shutil.copytree if nuevo.is_dir() else shutil.copy2)(nuevo, destino)

def main():
    if PLUGIN == COMPARTIDO or COMPARTIDO in PLUGIN.parents:
        sys.exit("Ejecuta el instalador desde el repositorio NOVORA-LINK, no desde la copia instalada.")
    tmp = HOME / ".novora-code-tmp"
    shutil.rmtree(tmp, ignore_errors=True)
    base = tmp / "plugin"
    shutil.copytree(PLUGIN, base, ignore=shutil.ignore_patterns("__pycache__"))
    for md in base.rglob("*.md"):
        t = md.read_text(encoding="utf-8").replace(RELATIVA, COMPARTIDO.as_posix())
        # Ruta entre comillas completas: la carpeta del usuario puede tener espacios.
        t = re.sub(rf'python ({re.escape(COMPARTIDO.as_posix())}[^\s`]*)', r'python "\1"', t)
        md.write_text(t, encoding="utf-8", newline="\n")

    colocar(base, COMPARTIDO)
    colocar(base, HOME / ".gemini" / "config" / "plugins" / "novora-code")
    for agente in sorted((base / "agents").glob("*.md")):
        colocar(agente, HOME / ".claude" / "agents" / agente.name)
    skills = sorted((base / "skills").glob("*/SKILL.md"))
    for origen in skills:
        nombre = origen.parent.name
        cabecera = origen.read_text(encoding="utf-8").split("---")[1]
        real = (COMPARTIDO / "skills" / nombre / "SKILL.md").as_posix()
        stub = tmp / "stubs" / nombre
        stub.mkdir(parents=True)
        (stub / "SKILL.md").write_text(f"---{cabecera}---\n\nLee y sigue `{real}`.\n",
                                       encoding="utf-8", newline="\n")
        for destino in (".claude", ".agents"):
            colocar(stub, HOME / destino / "skills" / nombre)
    shutil.rmtree(tmp)
    print(f"NOVORA-CODE instalado: {len(skills)} skills y 35 agentes. Copia compartida: {COMPARTIDO}")
    if RESPALDO.exists():
        print(f"Lo que se reemplazó quedó en: {RESPALDO}")

if __name__ == "__main__":
    main()
