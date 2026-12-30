# Lecciones Aprendidas — Cross-Platform (NOVORA-LINK & LINK Control)

- **[2026-12-30 | `seed`]** `Event-driven sobre polling`: Evitar bucles con `Thread.Sleep`, `Task.Delay`, `tokio::time::interval` o `request_repaint_after` apretados -> Usar eventos de socket, pipes, canales o eventos del SO.
- **[2026-12-30 | `seed`]** `Preservar UHID Gamepad`: El servicio de accesibilidad de Android LINK Control no implementa UHID -> Mantener el comportamiento de gamepad de ExInEngine al reemplazar rutas heredadas de scrcpy.
- **[2026-12-30 | `seed`]** `Paridad de temas y protocolo`: Mantener alineados Protocolo v2 y los tokens *Platinum Air* / *Dark Carbon* entre Windows (WPF), Linux (Avalonia), Rust (`egui`/`layout-1.4.13.json`) y Apple.

- **[2026-12-30 | `win-ui-builder`]** `DOTNET_CLI_TELEMETRY_OPTOUT=1` en sandbox Windows: `dotnet build` falla por `SecurityException` en registro si no se define `DOTNET_CLI_TELEMETRY_OPTOUT=1` antes de invocarlo.
- **[2026-12-30 | `android-service-builder`]** `Android.Net.Uri` en .NET Android: Nunca usar `==` entre `Android.Net.Uri` (compara referencias C#); comparar siempre con `string.Equals(a?.ToString(), b?.ToString(), StringComparison.Ordinal)`.
- **[2026-12-30 | `rust-engine-builder`]** Carreras de teardown asíncrono: Acompañar siempre el reemplazo de `shutdown_tx` con un contador `AtomicU64` de generación para que una sesión saliente nunca cierre `adb reverse` ni el canal de la nueva sesión.

- **[2026-12-30 | `installer-builder`]** PowerShell 5.1 `Set-StrictMode -Version Latest`: `$IsLinux`, `$IsMacOS` y `$IsWindows` no existen en PS 5.1 y lanzan `VariableIsUndefined`; proteger siempre con `$PSVersionTable.PSVersion.Major -ge 6`.
- **[2026-12-30 | `installer-builder`]** Pipes de procesos en .NET: Iniciar siempre `StandardOutput.ReadToEndAsync()` y `StandardError.ReadToEndAsync()` antes de `WaitForExit` y unir con `Task.WhenAll` para evitar deadlocks de buffer del SO.

- **[2026-12-30 | `win-relay-builder`]** Rust `impl Drop`: Nunca llamar `.lock().unwrap()` dentro de `impl Drop` (riesgo de doble pánico `SIGABRT` si el mutex está envenenado); usar `if let Ok(mut g) = m.lock()`.
- **[2026-12-30 | `rust-polish-builder`]** Troceado UTF-8 en Rust: Nunca usar `.as_bytes().chunks(N)` + `from_utf8` sobre cadenas con acentos/emojis; alinear siempre los cortes con `str::is_char_boundary`.
- **[2026-12-30 | `android-capture-builder`]** `Handler.Post` en `DisposeAsync`: Comprobar siempre que `_handler?.Post(...) == true` antes de esperar un `TaskCompletionSource` interno y mover `HandlerThread.Join` a `Task.Run`.
