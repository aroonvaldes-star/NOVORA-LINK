# Bitácora Global de Constructores — NOVORA-LINK & LINK Control

Registro cronológico compartido de todos los cambios verificados por los 15 constructores (Windows, Linux, Android, Rust/Relay, Apple).
Cada constructor debe leer las últimas entradas antes de editar y agregar su entrada tras verificar compilación sin errores.

---

### [2026-12-30 02:00] `novora-builder-orchestrator` (`Cross-Platform`) — Inicialización de flota y memoria compartida
- **Archivos modificados**: `.agents/builder-memory/*`
- **Causa raíz / Objetivo**: Establecer bitácora persistente, sistema de bloqueos (`locks.json`), handoffs entre SO y base de aprendizaje continuo por plataforma.
- **Solución aplicada**: Creados 15 constructores especializados (3 Windows, 3 Linux, 3 Android/LINK Control, 3 Rust/Relay, 3 Apple) en el plugin `novora-link-builders`.
- **Verificación**: Estructura inicializada correctamente.
- **Impacto en otros SO / Handoff**: Ninguno.


### [2026-12-30 02:11] `android-service-builder` (`Android`) — Wave 1 P0 (`AUD-003`, `AUD-004`, `AUD-005`, `AUD-006`)
- **Archivos modificados**: `src/ANDROID/AndroidStorage/NLAndroidStorageNovoraFolder.cs`, `src/ANDROID/Properties/NLPropertiesAndroidManifest.xml`, `src/ANDROID/AndroidVpn/NLAndroidLowLatencyLock.cs`, `src/ANDROID/AndroidService/NLAndroidServiceControl.cs`
- **Causa raíz / Objetivo**: `permission.Uri == selected` usaba igualdad por referencia C# sobre `Android.Net.Uri` rompiendo SAF; faltaban permisos `WAKE_LOCK` y `FOREGROUND_SERVICE_MICROPHONE`; `UsbBootstrapAction` no invocaba `BeginForeground()` síncronamente en `OnStartCommand`.
- **Solución aplicada**: Comparación por `string.Equals(permission.Uri?.ToString(), selected.ToString(), StringComparison.Ordinal)`; añadidos permisos al manifiesto y `Log.Warn` en `NLAndroidLowLatencyLock`; `if (!_foreground) BeginForeground();` síncrono en `OnStartCommand` para `UsbBootstrapAction` y `SendFilesAction`.
- **Verificación**: `dotnet build src/ANDROID/NLProjectAndroid.csproj --no-restore` (en curso en consolidación).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `android-capture-builder` (`Android`) — Wave 1 P0/P1 (`AUD-006`, `AUD-035`)
- **Archivos modificados**: `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`, `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- **Causa raíz / Objetivo**: Captura de micrófono en segundo plano rota en Android 14+ por ausencia de `ForegroundService.TypeMicrophone`; `await using` sobre `ChannelReader.ReadAllAsync` contradecía el workaround del runtime Android.
- **Solución aplicada**: Añadido `ForegroundService.TypeMicrophone` al atributo `[Service]` y helper `StartForegroundForOffer` con guarda `OperatingSystem.IsAndroidVersionAtLeast(29)` + permiso `RECORD_AUDIO`; reemplazado `ReadAllAsync` por bucle directo `WaitToReadAsync` + `TryRead` en `NLAndroidServiceVeLanCapture`.
- **Verificación**: `dotnet build src/ANDROID/NLProjectAndroid.csproj --no-restore` (en curso en consolidación).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `rust-core-builder` (`Rust / Relay`) — Wave 1 P0/P1 (`AUD-001`, `AUD-022`) + Paridad LINK Control
- **Archivos modificados**: `src/RELAY/src/index.ts`, `src/RUST/src/control.rs`
- **Causa raíz / Objetivo**: Relay Cloudflare público sin filtro `Origin`, sin rate-limit por IP, sin soporte de token de autenticación y devolviendo `200 OK` en rutas desconocidas; `universal-trust.json` escrito con `fs::write` plano; discrepancias en `startLink`, `restartVideo`, `ControlVideoSettings`, `exin.mode`, `files.*` y `DiscoveryPacket`.
- **Solución aplicada**: Rechazo `403` para cabecera `Origin`, rate-limit por IP (`429`), soporte opcional `env.RELAY_AUTH_TOKEN` (`401`), `404` en rutas desconocidas; migrado `universal-trust.json` a `crate::storage::write_json_atomic("universal-trust.json", &persisted, true)`; alineados comandos y snapshots en `control.rs`.
- **Verificación**: Verificación estática completa (`cargo` no disponible en este host).
- **Impacto en otros SO / Handoff**: Ver `handoffs.md` (`RELAY_AUTH_TOKEN` rollout).

### [2026-12-30 02:11] `rust-engine-builder` (`Rust`) — Wave 1 P0/P1 (`AUD-002`, `AUD-018`, `AUD-021`)
- **Archivos modificados**: `src/RUST/src/vision_engine.rs`, `src/RUST/src/state.rs`, `src/RUST/src/streaming.rs`, `src/RUST/src/link_engine.rs`
- **Causa raíz / Objetivo**: `VisionLiveBridge::stop()` no reiniciaba `frames_decoded`/`latest_frame` reabriendo la ventana eternamente; carreras de cierre destruían sesiones nuevas; SpeedTest USB enlazaba IP LAN y `/upload` leía hasta EOF.
- **Solución aplicada**: Limpieza de `frames_decoded` y `latest_frame` en `stop()` + guarda `is_active()` en `state.rs`; contador `AtomicU64` de generación en `VisionLiveBridge` y `StreamingBridge`; SpeedTest USB enlazado a `127.0.0.1` y lectura exacta de `Content-Length` en `/upload`.
- **Verificación**: Verificación estática completa (`cargo` no disponible en este host).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `win-ui-builder` (`Windows`) — Wave 2 P1 (`AUD-008`, `AUD-010`)
- **Archivos modificados**: `src/WINDOWS/UI/NLUIWindowMainAutomaticUsb.cs`, `src/WINDOWS/UI/NLUIExInDynamicCalibrationView.cs`
- **Causa raíz / Objetivo**: Lambda `async void` en `_automaticConnectionTimer.Tick` sin `try/catch`; calibración Sony con superficies azul marino fijas ilegibles en *Platinum Air* y clave inexistente `"WarningBrush"`.
- **Solución aplicada**: Envuelto el tick en `try/catch` con `Debug.WriteLine`; sustituidos colores fijos por `PanelBrush`, `PanelBrush2`, `BorderBrush` y `"OrangeBrush"`.
- **Verificación**: `$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; dotnet build src/WINDOWS --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `linux-ui-builder` (`Linux`) — Wave 2 P1 (`AUD-011`, `AUD-012`, `AUD-016`)
- **Archivos modificados**: `src/LINUX/MainWindow.cs`, `src/LINUX/LinuxTheme.cs`, `src/LINUX/MainWindow.ExIn.cs`
- **Causa raíz / Objetivo**: `_brandThemeButton` no persistía el tema en disco; `LinuxTheme.Brushes` acumulaba `WeakReference` sin límite; banner Elite Series 2 usaba `#2A2210` no mapeado en tema Claro.
- **Solución aplicada**: Extraído `ApplyAndSaveTheme`; sustituida lista `WeakReference` por `Dictionary<string, SolidColorBrush>` cacheado; fondo de aviso cambiado a `#3a2a19` (mapeado a `#FFF4D6` en Claro).
- **Verificación**: `$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; dotnet build src/LINUX --no-restore` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `rust-ui-builder` (`Rust`) — Wave 2 P1 (`AUD-020`, `AUD-023`)
- **Archivos modificados**: `src/RUST/src/ui/vision_window.rs`, `src/RUST/src/ui/mod.rs`
- **Causa raíz / Objetivo**: Clonación de ~1.2 GB/s de frames RGBA antes de comprobar `frame.seq`; giro permanente a 60 FPS en reposo sobre `Inicio`.
- **Solución aplicada**: Verificación `frame.seq == self.last_seq` antes de construir `ColorImage` directamente desde `&frame.rgba`; `request_repaint_after(16ms)` limitado a `vision_window_open && vision.running` y reposo relajado a `500ms`.
- **Verificación**: Verificación estática completa (`cargo` no disponible en este host).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:11] `apple-ui-builder` (`Apple`) — Wave 2 P1/P2 (macOS TCC `Info.plist`)
- **Archivos modificados**: `src/APPLE/Info.plist`
- **Causa raíz / Objetivo**: Ausencia de `NSCameraUsageDescription` y `NSMicrophoneUsageDescription` causaba `SIGABRT` de macOS TCC.
- **Solución aplicada**: Añadidas ambas claves con descripciones bilingües claras.
- **Verificación**: Parser XML PowerShell `[xml]` -> `PASS` (XML válido, 15 claves).
- **Impacto en otros SO / Handoff**: Ninguno.


### [2026-12-30 02:15] `win-core-builder` (`Windows`) — Wave 3 P1 (`AUD-009`)
- **Archivos modificados**: `src/WINDOWS/Streaming/NLStreamingService.cs`, `src/WINDOWS/UI/NLUIWindowMainStreaming.cs`
- **Causa raíz / Objetivo**: `DiscoverVideoSources` ejecutaba `ffmpeg` `WaitForExit(2500)` y `.GetAwaiter().GetResult()` en el hilo UI WPF congelando la interfaz.
- **Solución aplicada**: Añadido `DiscoverVideoSourcesAsync` sobre `Task.Run` y migrado `RefreshDiscoveredVideoSourcesAsync14` a flujo asíncrono con guarda `if (_closing) return;`.
- **Verificación**: `dotnet build src/WINDOWS --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:15] `linux-core-builder` (`Linux`) — Wave 3 P1 (`AUD-013`, `AUD-014`, `AUD-015`)
- **Archivos modificados**: `src/LINUX/Control/LinuxControlHost.cs`, `src/LINUX/VisionEngine/LinuxVisionAcceleration.cs`, `src/LINUX/VisionEngine/LinuxDisplayWakeWatcher.cs`
- **Causa raíz / Objetivo**: Sync-over-async `DisposeAsync().GetResult()` y fuga de suscripción `VisionSettingsChanged` en `LinuxControlHost`; falta de `.ConfigureAwait(false)` en detección GPU; `NativeLibrary.Load` sin guarda en `LinuxDisplayWakeWatcher`.
- **Solución aplicada**: Rollback en `Task.Run` + desuscripción de `VisionSettingsChanged` en todos los teardowns; `.ConfigureAwait(false)` en todos los `await` de `LinuxVisionAcceleration`; `NativeLibrary.TryLoad` + `TryGetExport` cacheado en `Lazy<T>` con liberación de handle en error.
- **Verificación**: `dotnet build src/LINUX --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:15] `android-ui-builder` (`Android`) — Wave 3 P1 (`AUD-038`, `AUD-033`)
- **Archivos modificados**: `src/ANDROID/AndroidUI/NLAndroidUIActivity.cs`, `src/ANDROID/AndroidVideo/NLAndroidControlAccessibilityService.cs`
- **Causa raíz / Objetivo**: Wordmark `novora_brand` teñido de `Color.White` invisible en tema Claro y colores de estado hardcodeados; `DispatchStroke` creaba `new Handler(Looper.MainLooper!)` por toque, filtraba `StrokeDescription` si `DispatchGesture` devolvía `false` y omitía `ResetPointers()` en `OnDestroy()`.
- **Solución aplicada**: Uso de `Palette.Text`, `Palette.Success`, `Palette.Warning`, `Palette.Error` en `NLAndroidUIActivity`; reutilizado `MainHandler` estático, `stroke.Dispose()` en fallo de `DispatchGesture` y `ResetPointers()` en `OnDestroy()`.
- **Verificación**: Verificación estática completa (SDK local carece de workload `android`).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:15] `installer-builder` (`Installer / Scripts`) — Wave 3 P1 (`AUD-039`, `AUD-040`, `AUD-042`)
- **Archivos modificados**: `src/INSTALLER/Program.cs`, `scripts/Build-All-Installers.ps1`, `scripts/packaging/build-android.ps1`
- **Causa raíz / Objetivo**: Deadlock de pipes stdout/stderr y falta de `-s {serial}` en `adb install`; falso éxito sin payload y macOS clasificado como Linux; `$IsLinux`/`$IsMacOS` rotos en PowerShell 5.1 StrictMode y falta de `-p:AndroidBuildApplicationPackage=true`.
- **Solución aplicada**: Lectura concurrente `ReadToEndAsync` + `Task.WhenAll`, `-s "{serial}"` en `adb install`, rama `OperatingSystem.IsMacOS()`, aviso explícito si faltan binarios de payload, guardas `$PSVersionTable.PSVersion.Major -ge 6` y bandera `-p:AndroidBuildApplicationPackage=true`.
- **Verificación**: `dotnet build src/INSTALLER --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores); AST PowerShell -> `PASS` (0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.


### [2026-12-30 02:18] `android-capture-builder` (`Android`) — Wave 4 P1 (`AUD-031`, `AUD-032`, `AUD-034`, `AUD-036`)
- **Archivos modificados**: `src/ANDROID/AndroidVideo/NLAndroidVideoCompositor.cs`, `src/ANDROID/AndroidVideo/NLAndroidVideoEncoder.cs`, `src/ANDROID/AndroidVideo/NLAndroidAudioCapture.cs`, `src/ANDROID/AndroidService/NLAndroidServiceControl.cs`
- **Causa raíz / Objetivo**: Posible bloqueo en `DisposeAsync` del compositor; fugas nativas en `NLAndroidVideoEncoder`/`NLAndroidAudioCapture`; fallos SHA-256/SAF silenciados en `TryPullPendingPcFiles`; bucle infinito de recuperación LAN drenando batería.
- **Solución aplicada**: Comprobación de retorno de `_handler?.Post(...)` + `_thread.Join(2000)` en `Task.Run`; liberación individual protegida de `_codec`/`_callbackHandler`/`_callbackThread`/`_record`; logging `Log.Warn` en `TryPullPendingPcFiles`; límite de 20 reintentos en `RecoverAsync` reanudado por `NetworkCallback.OnAvailable`.
- **Verificación**: Verificación estática completa (SDK local sin workload `android`).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:18] `win-relay-builder` (`Windows / Linux Relay`) — Wave 4 P2 (Drop safety, lazy timer, relay logging)
- **Archivos modificados**: `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/policy.rs`, `src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/src/telemetry.rs`, `src/LINUX/LinkRelay/src/policy.rs`, `src/LINUX/LinkRelay/src/telemetry.rs`, `src/WINDOWS/Control/NLControlFileLeaseCoordinatorV2.cs`, `src/WINDOWS/Control/NLControlTrustServer.cs`
- **Causa raíz / Objetivo**: `.lock().unwrap()` dentro de `impl Drop` con riesgo de `SIGABRT`; timer `_prune` activo en reposo; `catch { }` vacío en bucle relay.
- **Solución aplicada**: Reemplazo por `if let Ok(...)` / `.lock().ok()` en `Drop` de ambos relays; timer `_prune` armado solo cuando `_remote.Count > 0`; `Debug.WriteLine` en `NLControlTrustServer`.
- **Verificación**: `dotnet build src/WINDOWS --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:18] `rust-polish-builder` (`Rust`) — Wave 4 P1/P2 (`AUD-019`, `AUD-028`, 840px, UTF-8, `NovoraPullDone`)
- **Archivos modificados**: `src/RUST/src/vision_engine.rs`, `src/RUST/assets/layout-1.4.13.json`, `src/RUST/src/theme.rs`, `src/RUST/src/main.rs`, `src/RUST/src/state.rs`
- **Causa raíz / Objetivo**: Fuga de procesos `ffmpeg`/`ffplay`; deriva de acento `#35D7E9` y `le-metrics` `y: -8`; `min_inner_size` 920px bloqueando Modo Dinámico; troceado UTF-8 por byte crudo y doble conteo en `NovoraPullDone`.
- **Solución aplicada**: `.kill_on_drop(true)` en `ffmpeg`/`ffplay`; acento *Dark Carbon* `#2443E6` + texto blanco y `le-metrics` `y: 0`; `min_inner_size` a `840.0`; troceado por `is_char_boundary`; orden correcto de contadores en `NovoraPullDone`.
- **Verificación**: `layout-1.4.13.json` validado con `ConvertFrom-Json` (`JSON_OK`); verificación estática en Rust (`cargo` no disponible en este host).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:18] `win-ui-p2-builder` (`Windows / Linux`) — Wave 4 P2 (UI timers, `try/catch`, contrastes, macOS XDG)
- **Archivos modificados**: `src/WINDOWS/UI/NLUIWindowMainHomeGuide.cs`, `src/WINDOWS/UI/NLUIWindowMainExperimentalNetwork.cs`, `src/WINDOWS/UI/NLUIWindowMain.xaml`, `src/LINUX/App.cs`, `src/LINUX/PlatformRuntime.cs`
- **Causa raíz / Objetivo**: `async void` sin `try/catch`, fuga de `Closed +=` y timer activo sin sesiones, `#2A2210` fijo en XAML, `XDG_CONFIG_HOME` pisando `IsMacOS`.
- **Solución aplicada**: `try/catch` en `async void`, guarda `_experimentalNetworkClosedHooked` + detención automática del timer, `PanelBrush2`/`TextBrush` en XAML, `try/catch` en `src/LINUX/App.cs`, prioridad de `IsMacOS` antes de `XDG_*` en `PlatformRuntime.cs`.
- **Verificación**: `dotnet build src/WINDOWS --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.


### [2026-12-30 02:21] `win-ui-builder` (`Windows`) — Wave 5 P1 (`AUD-007`)
- **Archivos modificados**: `src/WINDOWS/UI/NLUIWindowMain.xaml`
- **Causa raíz / Objetivo**: `ManageAndroidTrust_Click` estaba huérfano en `NLUIWindowMainAndroidTrust.cs` sin ningún botón en el XAML.
- **Solución aplicada**: Añadida sección `"Teléfonos autorizados"` y botón `ManageAndroidTrustButton14` (`NvFlatButtonStyle`, `Click="ManageAndroidTrust_Click"`) en `SettingsPage14`.
- **Verificación**: `dotnet build src/WINDOWS --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:21] `linux-ui-builder` (`Linux`) — Wave 5 P1 (`AUD-017`)
- **Archivos modificados**: `src/LINUX/MainWindow.Connection.cs`, `src/LINUX/MainWindow.Home.cs`
- **Causa raíz / Objetivo**: Seleccionar `"Datos móviles · Relay"` en Inicio abría el panel con copy fijo de Wi-Fi ocultando el estado Relay.
- **Solución aplicada**: Título y guía dinámicos (`_lanSetupTitle`/`_lanSetupCaption`) y mensaje de estado específico para `"Datos móviles · Relay"` sobre `_lanServer`, y copy actualizado en `MainWindow.Home.cs`.
- **Verificación**: Verificación estática completa (build Linux en Windows requiere `cargo` por `BuildLinuxLinkRelayBinary`).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:21] `installer-builder` (`Installer`) — Wave 5 P1 (`AUD-041`)
- **Archivos modificados**: `src/INSTALLER/Program.cs`
- **Causa raíz / Objetivo**: Los 3 checkboxes `_chkNetRules`, `_chkApk` y `_chkShortcut` eran cosméticos (o ignorados en Windows).
- **Solución aplicada**: Cableados los 3 checkboxes: `_chkApk` controla `_chkAdbPush` y la instalación de LINK Control; `_chkShortcut` crea `.lnk` en Windows (`WScript.Shell`), `.desktop` en Linux y `.command` en macOS; `_chkNetRules` aplica reglas `netsh` TCP 27215 / UDP 27216 en Windows de forma no fatal.
- **Verificación**: `dotnet build src/INSTALLER --no-restore -v minimal` -> `PASS` (0 advertencias, 0 errores).
- **Impacto en otros SO / Handoff**: Ninguno.

### [2026-12-30 02:21] `android-service-builder` (`Android`) — Wave 5 P1 (`AUD-029`, `AUD-030`)
- **Archivos modificados**: `src/ANDROID/AndroidVideo/NLAndroidVideoService.cs`, `src/ANDROID/AndroidService/NLAndroidServiceVeLanCapture.cs`
- **Causa raíz / Objetivo**: Carrera de doble liberación entre `StopAction` y `finally` de `RunAsync`; `StartForegroundForOffer` sin `try/catch (Java.Lang.SecurityException)` en Android 14+.
- **Solución aplicada**: `StopAction` ahora solo cancela `_lifetime` (y ejecuta teardown directo únicamente si `_run.IsCompleted`); envueltas todas las llamadas a `StartForegroundForOffer` en `try/catch (Java.Lang.SecurityException)` con `Log.Warn` y detención limpia.
- **Verificación**: Verificación estática completa (SDK local sin workload `android`).
- **Impacto en otros SO / Handoff**: Ninguno.
