# NOVORA project context

- LINK Control (`src/LINK Control`) is NOVORA's Android companion app. It handles the authorized PC connection, screen and audio capture, remote control, and the Android side of LinkEngine and VisionEngine.
- App Control is the intended Android capture source for VisionEngine over USB and LAN. Prefer its existing `MediaProjection`/`MediaCodec` services when replacing the legacy scrcpy server path.
- The project goal is to remove scrcpy executables and runtime dependencies from NOVORA and use NOVORA's own Android capture service. Preserve working video, audio, and control over USB and LAN while doing so.
- ExInEngine's standalone gamepad currently uses a shell-side UHID control path through the legacy Android server. Preserve gamepad behavior when replacing that server; App Control's accessibility service does not currently implement UHID.
- LinkEngine's native relay includes source derived from Gnirehtet. Removing Gnirehtet fully requires replacing that relay implementation, not just renaming files or removing attribution.
- Keep required third-party license notices for any code or binary that remains; remove a notice only after its corresponding dependency or derived code is gone.

## graphify

This project has a knowledge graph at graphify-out/ with god nodes, community structure, and cross-file relationships.

When the user types `/graphify`, use the installed graphify skill or instructions before doing anything else.

Rules:
- When graphify-out/graph.json exists, run `graphify query "<question>"` before your first grep, search or source-file read for a codebase question, and put this rule in every subagent prompt that explores code. Read raw files only for lines the graph or an earlier read already located. Use `graphify path "<A>" "<B>"` for relationships and `graphify explain "<concept>"` for focused concepts. When the answer is under a Markdown heading, `graphify section "<heading>"` prints that section's text, so the .md need not be opened. These return a scoped subgraph, usually much smaller than GRAPH_REPORT.md or raw grep output.
- Dirty graphify-out/ files are expected after hooks or incremental updates; dirty graph files are not a reason to skip graphify. Only skip graphify if the task is about stale or incorrect graph output, or the user explicitly says not to use it.
- If graphify-out/wiki/index.md exists, use it for broad navigation instead of raw source browsing.
- Read graphify-out/GRAPH_REPORT.md only for broad architecture review or when query/path/explain do not surface enough context.
- After modifying code, run `graphify update .` to keep the graph current (AST-only, no API cost).
- A committed graphify-out/graph.json is rewritten whole on every build, so a large diff to it in a pull request is expected. Do not flag it as churn or suggest skipping the graph rebuild or its hooks.

## NOVORA-CODE

For code tasks, follow `.agents/plugins/novora-code/skills/novora-code/SKILL.md` (sectors, roles, shared log).

- Before editing: run `python .agents/plugins/novora-code/skills/novora-code/scripts/bitacora.py tablero` and lock the paths you will change.
- After verifying: add a log entry in `.agents/builder-memory/bitacora.md` with the same script and release your locks.
