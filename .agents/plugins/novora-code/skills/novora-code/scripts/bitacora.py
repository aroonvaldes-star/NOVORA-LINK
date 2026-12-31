#!/usr/bin/env python3
"""Bitácora, bloqueos, handoffs y lecciones compartidos en .agents/builder-memory."""
import argparse, json, os, re, sys, time
from contextlib import contextmanager
from datetime import datetime
from pathlib import Path

def raiz():
    for p in [Path.cwd(), *Path.cwd().parents]:
        if (p / "AGENTS.md").is_file() and (p / "src").is_dir():
            return p
    sys.exit("Ejecuta este comando dentro del repositorio NOVORA-LINK.")

def leer(p, defecto=""):
    return p.read_text(encoding="utf-8") if p.is_file() else defecto

@contextmanager
def guardia(mem):
    """Evita que dos agentes del mismo checkout escriban a la vez."""
    g = mem / ".guard"
    for _ in range(100):
        try:
            os.close(os.open(g, os.O_CREAT | os.O_EXCL | os.O_WRONLY))
            break
        except FileExistsError:
            time.sleep(0.1)
    else:
        sys.exit(f"Memoria ocupada. Si ningún agente está escribiendo, borra {g}")
    try:
        yield
    finally:
        g.unlink(missing_ok=True)

def anexar(p, bloque):
    previo = leer(p)
    with p.open("a", encoding="utf-8", newline="\n") as f:
        f.write(("" if not previo or previo.endswith("\n") else "\n") + bloque)

def norm(r):
    r = os.path.normpath(r.replace("\\", "/")).replace("\\", "/")
    if r in (".", "..") or r.startswith(("../", "/")):
        sys.exit(f"Ruta no válida (usa rutas dentro del repositorio): {r}")
    return r

def chocan(a, b):
    a, b = a.lower(), b.lower()
    return a == b or a.startswith(b + "/") or b.startswith(a + "/")

def entradas(mem):
    partes = re.split(r"(?m)^(?=### \[)", leer(mem / "bitacora.md"))
    return [e.strip() for e in partes if e.startswith("### [")]

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    sub = ap.add_subparsers(dest="cmd", required=True)
    def cmd(nombre, *campos):
        c = sub.add_parser(nombre)
        for campo in campos:
            c.add_argument("--" + campo, required=True)
        return c
    v = cmd("ver"); v.add_argument("-n", type=int, default=5); v.add_argument("--buscar")
    cmd("tablero")
    cmd("agregar", "agente", "plataforma", "titulo", "archivos", "causa", "solucion", "verificacion").add_argument("--impacto", default="Ninguno.")
    cmd("bloquear", "agente", "sector").add_argument("rutas", nargs="+")
    lib = cmd("liberar", "agente"); lib.add_argument("rutas", nargs="*")
    cmd("handoff", "de", "para", "detalle")
    cmd("cerrar", "por", "buscar")
    cmd("leccion", "plataforma", "autor", "texto")
    a = ap.parse_args()

    mem = raiz() / ".agents" / "builder-memory"
    (mem / "lessons").mkdir(parents=True, exist_ok=True)
    locks_p, hand_p = mem / "locks.json", mem / "handoffs.md"

    def locks():
        return json.loads(leer(locks_p, '{"activeLocks": []}'))["activeLocks"]

    def guardar_locks(lista):
        tmp = locks_p.with_suffix(".tmp")
        tmp.write_text(json.dumps({"activeLocks": lista}, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        os.replace(tmp, locks_p)

    ahora = datetime.now()
    if a.cmd == "ver":
        es = [e for e in entradas(mem) if not a.buscar or a.buscar.lower() in e.lower()]
        print("\n\n".join(es[-a.n:]) if es and a.n > 0 else "Sin entradas.")
    elif a.cmd == "tablero":
        print("# Tablero de Estado Compartido\n\n## Bloqueos")
        for l in locks():
            print(f"- {l.get('path')} · {l.get('agent')} ({l.get('sector')}) desde {l.get('since')}")
        if not locks():
            print("- Ninguno")
        abiertos = [x for x in leer(hand_p).splitlines() if x.startswith("- **[OPEN |")]
        print("\n## Handoffs abiertos\n" + ("\n".join(abiertos) or "- Ninguno"))
        print("\n## Últimas entradas de bitácora")
        for e in entradas(mem)[-5:]:
            print("- " + e.splitlines()[0].lstrip("# "))
    elif a.cmd == "agregar":
        with guardia(mem):
            anexar(mem / "bitacora.md",
                f"\n### [{ahora:%Y-%m-%d %H:%M}] `{a.agente}` (`{a.plataforma}`) — {a.titulo}\n"
                f"- **Archivos modificados**: {a.archivos}\n- **Causa raíz / Objetivo**: {a.causa}\n"
                f"- **Solución aplicada**: {a.solucion}\n- **Verificación**: {a.verificacion}\n"
                f"- **Impacto en otros SO / Handoff**: {a.impacto}\n")
        print("Entrada agregada.")
    elif a.cmd == "bloquear":
        with guardia(mem):
            actuales, rutas = locks(), [norm(r) for r in a.rutas]
            ajenos = [l for l in actuales if l.get("agent") != a.agente
                      and any(chocan(r, l.get("path", "")) for r in rutas)]
            if ajenos:
                sys.exit("BLOQUEADO: " + "; ".join(f"{l['path']} lo tiene {l['agent']} desde {l['since']}" for l in ajenos))
            propios = {l["path"] for l in actuales if l.get("agent") == a.agente}
            actuales += [{"path": r, "agent": a.agente, "sector": a.sector, "since": f"{ahora:%Y-%m-%d %H:%M}"}
                         for r in rutas if r not in propios]
            guardar_locks(actuales)
        print("Bloqueo registrado: " + ", ".join(rutas))
    elif a.cmd == "liberar":
        with guardia(mem):
            rutas = {norm(r) for r in a.rutas}
            actuales = locks()
            quedan = [l for l in actuales if l.get("agent") != a.agente or (rutas and l.get("path") not in rutas)]
            guardar_locks(quedan)
        print(f"Liberados: {len(actuales) - len(quedan)}")
    elif a.cmd == "handoff":
        with guardia(mem):
            anexar(hand_p, f"- **[OPEN | {ahora:%Y-%m-%d}]** De `{a.de}` para `{a.para}`: {a.detalle}\n")
        print("Handoff abierto.")
    elif a.cmd == "cerrar":
        with guardia(mem):
            lineas = leer(hand_p).split("\n")
            idx = [i for i, x in enumerate(lineas) if x.startswith("- **[OPEN |") and a.buscar.lower() in x.lower()]
            if len(idx) != 1:
                sys.exit(f"Coinciden {len(idx)} handoffs abiertos; usa un texto que identifique solo uno.")
            lineas[idx[0]] = re.sub(r"\[OPEN \| [\d-]+\]", f"[DONE | {ahora:%Y-%m-%d} by {a.por}]", lineas[idx[0]])
            hand_p.write_text("\n".join(lineas), encoding="utf-8", newline="\n")
        print("Handoff cerrado.")
    elif a.cmd == "leccion":
        nombre = re.sub(r"[^a-z-]", "", a.plataforma.lower()) or "cross-platform"
        with guardia(mem):
            anexar(mem / "lessons" / f"{nombre}.md", f"- **[{ahora:%Y-%m-%d} | `{a.autor}`]** {a.texto}\n")
        print(f"Lección guardada en lessons/{nombre}.md")

if __name__ == "__main__":
    for s in (sys.stdout, sys.stderr):
        s.reconfigure(encoding="utf-8")
    main()
