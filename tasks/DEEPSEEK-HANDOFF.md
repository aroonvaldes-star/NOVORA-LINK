# Handoff para DeepSeek — NOVORA-LINK

## Estado de la publicación

La versión histórica NOVORA 1.2.0 quedó publicada en GitHub como pre-release `v1.2.0`: https://github.com/aroonvaldes-star/NOVORA-LINK/releases/tag/v1.2.0. Incluye un ZIP autónomo Windows x64 y checksum SHA-256. Se etiquetó a partir del tag histórico `1.0.1`, con una corrección de compilación en `UpdateService.cs`. Es una aplicación de «Modo prueba final»: conexión y recuperación son simuladas; no presentarla como funcionalidad Android real. El producto actual en `Dev_Local` sigue en la serie 1.4.

## Trabajo pendiente para NOVORA-LINK

Usa `tasks/todo.md` y `tasks/plan.md` como fuente de alcance y criterios. Las tareas 1 y 7 están marcadas como completadas. El siguiente trabajo es **Task 2**, después Task 3; luego Tasks 4–6 para LinkEngine y Task 8 para telemetría ExIn. Tasks 9–10 requieren primero aprobar la especificación Dark; Task 11 es una revisión aislada de cambios XAML existentes. Completa también los checkpoints documentados.

Antes de modificar nada, inspecciona `git status` de `Dev_Local`: hay numerosos cambios locales preexistentes y no deben perderse ni mezclarse a ciegas. Comprueba las rutas reales actuales, porque los paths de algunos planes pueden haber quedado antiguos tras renombres. Trabaja por lotes pequeños y registra resultados y límites de verificación. No publiques, hagas push ni reetiquetes releases.

## Auditoría inicial de DeepSeek (solo lectura, 2026-11-20)

Task 2 ya no requiere migrar rutas en código: DeepSeek inspeccionó los 27 `.csproj` de `tests/`, halló cero rutas activas antiguas, cero fuentes literales/globs faltantes y seis condiciones `Exists`, todas verdaderas. Los siete `Compile Include` parametrizados resuelven a fuentes existentes. El diff propuesto para Task 2 es vacío. Los directorios actuales son `src/WINDOWS`, `src/ANDROID`, `src/LINUX` y `src/APPLE`; varios paths en `todo.md`/`plan.md` están obsoletos.

Pendiente para cerrar Task 2: ejecutar las suites afectadas individualmente, verificar el benchmark `NOVORA.FileProtocol.Benchmark`, documentar el bloqueo `0x800711C7` de `NOVORA.ExInSession.Tests` si persiste y evaluar el build Release de la solución. Después reportar resultados; no hacer commit, push ni publicación.

Hallazgo que debe preservarse para una tarea separada: el diff preexistente de `.github/workflows/securitycodescan.yml` contiene texto corrupto en el nombre de rama (`NOVOPedir a Codex...RA-LINK`). No editarlo como parte de Task 2 ni descartarlo; dejar constancia y pedir instrucción antes de corregirlo.
