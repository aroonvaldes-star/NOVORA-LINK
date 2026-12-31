#!/usr/bin/env python3
"""Genera agentes y accesos para cada IA a partir de sectors.json. Repetible."""
import json
from pathlib import Path

AQUI = Path(__file__).resolve().parent
PLUGIN = AQUI.parents[2]
RAIZ = PLUGIN.parents[2]
ROLES = {
    "director": ("Director", "novora-director", True),
    "auditor": ("Auditor", "novora-auditor", True),
    "ingeniero": ("Ingeniero", "novora-ingeniero", False),
    "co1": ("Co-1", "novora-co-agentes", False),
    "co2": ("Co-2", "novora-co-agentes", False),
}

def escribir(p, texto):
    p.parent.mkdir(parents=True, exist_ok=True)
    p.write_text(texto, encoding="utf-8", newline="\n")

def main():
    sectores = json.loads((AQUI / "sectors.json").read_text(encoding="utf-8"))
    n = 0
    for clave, s in sectores.items():
        for rol, (titulo, skill, lectura) in ROLES.items():
            nombre = f"novora-{clave.lower()}-{rol}"
            cuerpo = (
                f"Eres el {titulo} del sector {s['nombre']} de NOVORA-LINK. Respondes en español.\n\n"
                f"Lee y cumple `AGENTS.md`, `.agents/plugins/novora-code/skills/novora-code/SKILL.md` "
                f"y `.agents/plugins/novora-code/skills/{skill}/SKILL.md`.\n"
                + ("Lee además `.agents/plugins/novora-code/skills/novora-rust/SKILL.md`.\n" if clave == "Rust" else "")
                + ("No modificas código.\n" if lectura else "")
                + "\nTus rutas:\n" + "".join(f"- `{r}`\n" for r in s["rutas"])
            )
            cab = f"---\nname: {nombre}\ndescription: {titulo} de {s['nombre']} en NOVORA-LINK.\n"
            herramientas = "tools: Read, Grep, Glob, Bash\n" if lectura else ""
            escribir(RAIZ / ".claude" / "agents" / f"{nombre}.md", cab + herramientas + "---\n\n" + cuerpo)
            escribir(PLUGIN / "agents" / f"{nombre}.md", cab + "---\n\n" + cuerpo)
            n += 1

    # Accesos cortos: apuntan al original para que no haya copias que se desfasen.
    skills = sorted((PLUGIN / "skills").glob("*/SKILL.md"))
    for origen in skills:
        cabecera = origen.read_text(encoding="utf-8").split("---")[1]
        rel = origen.relative_to(RAIZ).as_posix()
        stub = f"---{cabecera}---\n\nLee y sigue `{rel}` (ruta desde la raíz del repositorio).\n"
        for destino in (".agents/skills", ".claude/skills"):
            escribir(RAIZ / destino / origen.parent.name / "SKILL.md", stub)
    print(f"{n} agentes y {len(skills)} skills enlazadas.")

if __name__ == "__main__":
    main()
