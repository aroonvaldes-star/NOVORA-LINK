# Sistema de Instaladores Multiplataforma NOVORA-LINK

Este directorio y el subsistema `scripts/packaging/` gestionan la compilación y empaquetado de NOVORA-LINK para todas las plataformas soportadas: **Android** y **PC (Windows, Linux, macOS)**.

---

## 1. Instaladores Generados por Plataforma

| Plataforma | Formato de Instalador | Destino / Salida | Características |
|---|---|---|---|
| **Android** | APK (`LinkControl-*.apk`) | `artifacts/installers/` | Aplicación móvil LINK Control (`com.linkcontrol.novora`), arquitectura ARM64, firma digital y descriptor JSON. |
| **Windows** | Inno Setup (`NOVORA-Setup-*.exe`) | `artifacts/installers/` | Instalador unificado x64, incluye runtime autónomo .NET 8, EULA, herramientas ADB/FFmpeg y el APK de Android integrado. |
| **Linux** | Paquete Debian (`novora-link_*_amd64.deb`) | `artifacts/installers/` | Instalación nativa en Debian/Ubuntu en `/opt/novora-link` con enlace en `/usr/bin`, lanzador `.desktop` e icono de sistema. |
| **Linux** | Instalador universal (`*-installer.sh`) | `artifacts/installers/` | Instalador ejecutable autónomo con soporte `--install` (sistema), `--user-install` (usuario) e `--install-apk` (despliegue directo por ADB). |
| **Linux** | Portable Tarball (`*.tar.gz`) | `artifacts/installers/` | Archivo comprimido con la suite completa y script lanzador `novora-link.sh`. |
| **macOS** | Bundle y ZIP/DMG (`NOVORA-LINK-*.zip/.dmg`) | `artifacts/installers/` | `NOVORA-LINK.app` con bundle `Info.plist`, icono, cliente Avalonia y APK de Android en `SharedSupport`. |

---

## 2. Generación Local con un Solo Comando

### En Linux / macOS (Bash):
Para compilar y empaquetar todas las plataformas soportadas localmente:
```bash
./scripts/Build-All-Installers.sh --platform all --version 1.4.0 --android-version 1.4.128
```

O para plataformas específicas:
```bash
./scripts/Build-All-Installers.sh --platform android
./scripts/Build-All-Installers.sh --platform linux
./scripts/Build-All-Installers.sh --platform macos
```

### En Windows / Multiplataforma (PowerShell Core):
```powershell
pwsh -File ./scripts/Build-All-Installers.ps1 -Platform all -Version 1.4.0 -AndroidVersion 1.4.128
```

---

## 3. Scripts de Empaquetado Especializados (`scripts/packaging/`)

- `build-android.sh`: Compila el proyecto `src/ANDROID/NLProjectAndroid.csproj`, localiza el APK firmado, calcula el hash SHA-256 y emite `NLAndroidRelease.json`.
- `build-linux.sh`: Publica el proyecto `src/LINUX/NOVORA.Linux.csproj` (`linux-x64`), copia el APK móvil en `Android/LinkControl.apk` y genera el tarball, el instalador shell y el paquete `.deb`.
- `make_deb.py`: Generador de paquetes Debian en Python puro (sin dependencia de `dpkg-deb` ni `ar`), garantizando portabilidad en cualquier distribución o contenedor.
- `build-macos.sh`: Publica `src/APPLE/NOVORA.Apple.csproj` (`osx-x64`/`osx-arm64`), ensambla `NOVORA-LINK.app` y genera el archivo distribuible.
- `build-windows.ps1`: Publica `src/WINDOWS/NLProjectDesktop.csproj` (`win-x64`), empaqueta dependencias de compliance y ejecuta Inno Setup (`NOVORA.Installer.iss`).

---

## 4. Automatización en CI/CD (GitHub Actions)

El workflow `.github/workflows/package-all.yml` se dispara automáticamente en cada tag de versión (`v*.*`) o mediante ejecución manual (`workflow_dispatch`):
1. **Fase Android**: Compila `LinkControl.apk` en `ubuntu-latest`.
2. **Fase Matrix (Windows, Linux, macOS)**: Descargan el APK generado y compilan sus respectivos instaladores en paralelo en sus sistemas nativos (`windows-latest`, `ubuntu-latest`, `macos-latest`).
3. **Fase Release**: Reúne todos los instaladores (`.exe`, `.deb`, `.sh`, `.tar.gz`, `.dmg`, `.zip`, `.apk`), calcula `SHA256SUMS.txt` y los publica automáticamente en GitHub Releases.

---

## 5. Instrucciones y Advertencias para LINK Control (Android)

Para que el cliente de escritorio (Windows, Linux o macOS) pueda proyectar la pantalla con baja latencia y controlar el teléfono, **es obligatorio conectar y configurar el teléfono Android**:

### Advertencia Previa
El teléfono **debe estar conectado por cable USB de datos** (no solo de carga) con la **Depuración por USB autorizada**. Sin este paso, el enlace inicial por cable y el despliegue automático del APK no podrán completarse.

### Paso a Paso para la Instalación en el Teléfono:
1. **Habilitar Opciones de desarrollador:**
   - En tu teléfono Android, abre **Ajustes > Acerca del teléfono > Información de software**.
   - Toca **7 veces seguidas** sobre **"Número de compilación"** hasta ver el mensaje *"¡Ya eres desarrollador!"*.
2. **Activar Depuración por USB:**
   - Regresa al menú principal de Ajustes y entra en **Opciones de desarrollador**.
   - Busca y activa el interruptor **"Depuración por USB"**.
3. **Conexión a la PC y Huella RSA:**
   - Conecta el cable USB entre el teléfono y la PC.
   - En la pantalla del teléfono aparecerá un diálogo emergente: *"¿Permitir depuración USB desde este equipo?"*.
   - Marca la casilla **"Permitir siempre desde este equipo"** y pulsa **Permitir**.
4. **Despliegue del APK:**
   - **Automático:** Ejecuta el asistente del instalador o el comando:
     ```bash
     novora-link --install-apk
     ```
   - **Manual:** Si prefieres instalarlo manualmente, copia el archivo `LinkControl.apk` (ubicado dentro de la carpeta `Android/` de tu instalación) a la memoria de tu teléfono e instálalo habilitando la instalación de aplicaciones desconocidas.
5. **Permisos en el Teléfono (Primer Arranque):**
   - Abre **LINK Control** en el teléfono.
   - **Servicio de Accesibilidad:** Concede el permiso del servicio *NOVORA* para permitir el control de teclado y ratón/mando desde la PC.
   - **Captura de Pantalla:** Al iniciar sesión VisionEngine, pulsa *"Iniciar ahora"* en el aviso de captura de pantalla (MediaProjection) de Android.

---

## 6. Instrucciones Específicas para Apple macOS

### Instalación del Paquete DMG:
1. Abre el archivo `NOVORA-LINK-1.4.0-macOS-*.dmg` (o descomprime el `.zip`).
2. En la ventana del instalador, arrastra el icono **NOVORA-LINK.app** a la carpeta **Applications**.

### Advertencia de Gatekeeper (Desarrollador no verificado):
Si al abrir la aplicación macOS muestra el aviso *"NOVORA-LINK no se puede abrir porque Apple no puede comprobar si contiene software malicioso"*:
1. Abre **Ajustes del Sistema > Privacidad y seguridad**.
2. Desplázate hacia abajo hasta la sección **Seguridad** y haz clic en **"Abrir de todos modos"**.
3. Confirma introduciendo tu contraseña o Touch ID.
*(Alternativa por Terminal: `xattr -cr /Applications/NOVORA-LINK.app`)*.

### Permisos de Sistema Requeridos en macOS (TCC):
Para operar VisionEngine y ExInEngine en Mac:
- **Accesibilidad:** Entra a *Ajustes del Sistema > Privacidad y seguridad > Accesibilidad* y activa la casilla para **NOVORA-LINK** (necesario para inyectar clicks y pulsaciones).
- **Grabación de Pantalla y Audio:** Entra a *Ajustes del Sistema > Privacidad y seguridad > Grabación de pantalla y audio del sistema* y autoriza a **NOVORA-LINK**.

### Conexión de Accesorios USB en macOS:
En versiones recientes de macOS (Ventura, Sonoma, Sequoia):
- Al conectar el teléfono por cable USB a la Mac, macOS mostrará la notificación: *"¿Permitir que el accesorio se conecte a esta Mac?"*. Haz clic en **Permitir**.


