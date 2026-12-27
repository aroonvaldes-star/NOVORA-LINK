#!/usr/bin/env bash
# ==============================================================================
# NOVORA-LINK: Build and package Linux Client (Tarball, Installer, and .deb)
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../.." && pwd)"
LINUX_DIR="${ROOT_DIR}/src/LINUX"
OUTPUT_DIR="${ROOT_DIR}/artifacts/installers"
PUBLISH_DIR="${ROOT_DIR}/artifacts/publish/linux-x64"
STAGING_DIR="${ROOT_DIR}/artifacts/staging/linux"
ANDROID_DIR="${ROOT_DIR}/artifacts/android-release"

mkdir -p "${OUTPUT_DIR}" "${PUBLISH_DIR}" "${STAGING_DIR}"

VERSION="1.4.0"
BUNDLE_APK=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version)
      VERSION="$2"
      shift 2
      ;;
    --output-dir)
      OUTPUT_DIR="$2"
      shift 2
      ;;
    --bundle-apk)
      BUNDLE_APK="$2"
      shift 2
      ;;
    *)
      echo "Argumento desconocido: $1" >&2
      exit 1
      ;;
  esac
done

echo "============================================================"
echo " NOVORA-LINK: Empaquetador Linux (x64)"
echo " Versión: ${VERSION}"
echo "============================================================"

# 1. Compilar y publicar self-contained
echo "[1/5] Publicando binarios de Linux (.NET 8 self-contained linux-x64)..."
dotnet publish "${LINUX_DIR}/NOVORA.Linux.csproj" \
  -c Release \
  -r linux-x64 \
  --self-contained true \
  -p:Version="${VERSION}" \
  -o "${PUBLISH_DIR}"

# 2. Verificar o integrar el APK de Android
echo "[2/5] Integrando compañero móvil Android (LinkControl.apk)..."
mkdir -p "${PUBLISH_DIR}/Android"
if [[ -n "${BUNDLE_APK}" && -f "${BUNDLE_APK}" ]]; then
  cp -f "${BUNDLE_APK}" "${PUBLISH_DIR}/Android/LinkControl.apk"
elif [[ -f "${ANDROID_DIR}/LinkControl.apk" ]]; then
  cp -f "${ANDROID_DIR}/LinkControl.apk" "${PUBLISH_DIR}/Android/LinkControl.apk"
  if [[ -f "${ANDROID_DIR}/NLAndroidRelease.json" ]]; then
    cp -f "${ANDROID_DIR}/NLAndroidRelease.json" "${PUBLISH_DIR}/Android/NLAndroidRelease.json"
  fi
else
  echo "[Warn] No se encontró LinkControl.apk previo. Intentando compilarlo..."
  if "${SCRIPT_DIR}/build-android.sh"; then
    cp -f "${ANDROID_DIR}/LinkControl.apk" "${PUBLISH_DIR}/Android/LinkControl.apk"
  else
    echo "[Warn] No fue posible compilar APK en este entorno. Se omitirá del paquete local."
  fi
fi

# Copiar Legal y Licencias
mkdir -p "${PUBLISH_DIR}/Legal"
if [[ -d "${ROOT_DIR}/Legal" ]]; then
  cp -rf "${ROOT_DIR}/Legal/"* "${PUBLISH_DIR}/Legal/" || true
fi
for lic in "LICENSE" "LICENSE.en.md" "NOTICE" "PRIVACY.md" "TRADEMARKS.md"; do
  if [[ -f "${ROOT_DIR}/${lic}" ]]; then
    cp -f "${ROOT_DIR}/${lic}" "${PUBLISH_DIR}/${lic}"
  fi
done

# Copiar relay nativo si existe
mkdir -p "${PUBLISH_DIR}/Tools/LinkEngine"
RELAY_SRC="${LINUX_DIR}/LinkRelay/target/release/novora-linkengine-relay"
if [[ -f "${RELAY_SRC}" ]]; then
  cp -f "${RELAY_SRC}" "${PUBLISH_DIR}/Tools/LinkEngine/novora-linkengine-relay"
  chmod 755 "${PUBLISH_DIR}/Tools/LinkEngine/novora-linkengine-relay"
fi

# 3. Generar archivo ejecutable lanzador
cat > "${PUBLISH_DIR}/novora-link.sh" << 'LAUNCHER'
#!/usr/bin/env bash
set -euo pipefail

SOURCE="${BASH_SOURCE[0]}"
while [[ -L "${SOURCE}" ]]; do
  DIR="$(cd -P "$(dirname "${SOURCE}")" && pwd)"
  SOURCE="$(readlink "${SOURCE}")"
  [[ "${SOURCE}" != /* ]] && SOURCE="${DIR}/${SOURCE}"
done
SCRIPT_DIR="$(cd -P "$(dirname "${SOURCE}")" && pwd)"

if [[ "${1:-}" == "--install-apk" ]]; then
  APK_PATH=""
  for candidate in \
    "${SCRIPT_DIR}/Android/LinkControl.apk" \
    "/opt/novora-link/Android/LinkControl.apk" \
    "${HOME}/.local/opt/novora-link/Android/LinkControl.apk"; do
    if [[ -f "${candidate}" ]]; then
      APK_PATH="${candidate}"
      break
    fi
  done

  if [[ -z "${APK_PATH}" ]]; then
    echo "[Error] No se encontró LinkControl.apk junto a NOVORA-LINK (${SCRIPT_DIR}/Android/LinkControl.apk)." >&2
    exit 1
  fi

  if ! command -v adb >/dev/null 2>&1; then
    echo "[Error] 'adb' no está instalado o no está en PATH. Instala 'adb' (ej. android-tools-adb) y vuelve a intentarlo." >&2
    echo "        APK disponible en: ${APK_PATH}" >&2
    exit 1
  fi

  echo "Buscando dispositivos Android conectados vía ADB..."
  DEVICES="$(adb devices | awk 'NR>1 && $2=="device" {print $1}')"
  if [[ -z "${DEVICES}" ]]; then
    echo "[Error] No se detectó ningún dispositivo Android autorizado." >&2
    echo "        Conecta tu teléfono por USB, activa 'Depuración por USB' y acepta la huella RSA." >&2
    echo "        Ruta del APK: ${APK_PATH}" >&2
    exit 1
  fi

  echo "Dispositivo(s) detectado(s):"
  echo "${DEVICES}"
  echo "Instalando ${APK_PATH} mediante adb install -r..."
  adb install -r "${APK_PATH}"
  echo "[OK] LINK Control APK instalado correctamente en tu dispositivo Android."
  exit 0
fi

export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
exec "${SCRIPT_DIR}/NOVORA-LINK.Linux" "$@"
LAUNCHER
chmod +x "${PUBLISH_DIR}/novora-link.sh"

# 4. Generar Tarball portable (.tar.gz)
echo "[3/5] Creando archivo portable (.tar.gz)..."
TARBALL="${OUTPUT_DIR}/NOVORA-LINK-${VERSION}-linux-x64.tar.gz"
tar -czf "${TARBALL}" -C "${PUBLISH_DIR}" .
sha256sum "${TARBALL}" | awk '{print $1}' > "${TARBALL}.sha256"
echo " -> ${TARBALL}"

# 5. Generar Instalador Shell (.sh) con instalador interactivo y comandos
echo "[4/5] Creando instalador autoinstalable (.sh)..."
INSTALLER_SH="${OUTPUT_DIR}/NOVORA-LINK-${VERSION}-linux-x64-installer.sh"

cat > "${INSTALLER_SH}" << 'SH_EOF'
#!/usr/bin/env bash
# ==============================================================================
# NOVORA-LINK Linux Universal Installer
# ==============================================================================
set -euo pipefail

APP_NAME="NOVORA-LINK"
INSTALL_DIR="/opt/novora-link"
USER_INSTALL_DIR="${HOME}/.local/opt/novora-link"
BIN_LINK="/usr/local/bin/novora-link"
USER_BIN_LINK="${HOME}/.local/bin/novora-link"
DESKTOP_ENTRY="/usr/share/applications/novora-link.desktop"
USER_DESKTOP_ENTRY="${HOME}/.local/share/applications/novora-link.desktop"

usage() {
  cat << USAGE_TXT
Uso: $0 [OPCIÓN]

Opciones:
  --install         Instalar para todo el sistema (requiere sudo / root en /opt/novora-link)
  --user-install    Instalar sólo para el usuario actual (~/.local/opt/novora-link)
  --install-apk     Detectar teléfono Android conectado y desplegar LinkControl.apk por ADB
  --uninstall       Desinstalar NOVORA-LINK del sistema
  --help            Mostrar esta ayuda
USAGE_TXT
  exit 0
}

TARGET_MODE="user"
if [[ "${EUID}" -eq 0 ]]; then
  TARGET_MODE="system"
fi

ACTION="install"
if [[ $# -gt 0 ]]; then
  case "$1" in
    --install)
      TARGET_MODE="system"
      ACTION="install"
      ;;
    --user-install)
      TARGET_MODE="user"
      ACTION="install"
      ;;
    --install-apk)
      ACTION="install-apk"
      ;;
    --uninstall)
      ACTION="uninstall"
      ;;
    --help|-h)
      usage
      ;;
    *)
      echo "Opción no reconocida: $1" >&2
      usage
      ;;
  esac
fi

install_apk() {
  local APK_PATH=""
  if [[ -f "${INSTALL_DIR}/Android/LinkControl.apk" ]]; then
    APK_PATH="${INSTALL_DIR}/Android/LinkControl.apk"
  elif [[ -f "${USER_INSTALL_DIR}/Android/LinkControl.apk" ]]; then
    APK_PATH="${USER_INSTALL_DIR}/Android/LinkControl.apk"
  elif [[ -f "${ROOT_DIR:-}/artifacts/android-release/LinkControl.apk" ]]; then
    APK_PATH="${ROOT_DIR:-}/artifacts/android-release/LinkControl.apk"
  fi

  if [[ -z "${APK_PATH}" || ! -f "${APK_PATH}" ]]; then
    echo "[Error] No se encontró LinkControl.apk en las rutas de instalación." >&2
    exit 1
  fi

  echo "============================================================"
  echo " [INSTRUCCIONES Y ADVERTENCIA PARA LINK CONTROL EN ANDROID]"
  echo "============================================================"
  echo " 1. Habilitar Opciones de desarrollador:"
  echo "    Ajustes > Acerca del teléfono > Tocar 7 veces 'Número de compilación'."
  echo " 2. Habilitar Depuración por USB:"
  echo "    Ajustes > Opciones de desarrollador > Activar 'Depuración por USB'."
  echo " 3. Conectar el teléfono a la PC mediante cable USB."
  echo " 4. Aceptar la huella RSA en la pantalla de tu teléfono:"
  echo "    Marca 'Permitir siempre desde este equipo' y presiona Permitir."
  echo " 5. Permisos en el teléfono al abrir la app:"
  echo "    Concede 'Servicio de Accesibilidad' y 'Captura de pantalla'."
  echo "============================================================"

  if ! command -v adb >/dev/null 2>&1; then
    echo "[AVISO] 'adb' no está instalado en PATH."
    echo "Puedes copiar el APK manualmente a tu teléfono desde:"
    echo "-> ${APK_PATH}"
    exit 0
  fi

  echo "Buscando dispositivos Android conectados..."
  local DEVICES
  DEVICES=$(adb devices | grep -w "device" || true)

  if [[ -z "${DEVICES}" ]]; then
    echo "[ADVERTENCIA] No se detectó ningún teléfono Android listo para instalar."
    echo "Verifica que el cable USB esté conectado y hayas aceptado la huella RSA en pantalla."
    echo "Ejecuta 'adb devices' para comprobar el estado."
    echo "Ruta manual del APK: ${APK_PATH}"
    exit 1
  fi

  echo "Dispositivo detectado:"
  echo "${DEVICES}"
  echo "Instalando ${APK_PATH} en el dispositivo..."
  adb install -r -d "${APK_PATH}"
  echo "[OK] LINK Control APK instalado exitosamente en tu teléfono."
  exit 0
}

uninstall_app() {
  echo "Desinstalando NOVORA-LINK..."
  rm -rf "${USER_INSTALL_DIR}"
  rm -f "${USER_BIN_LINK}" "${USER_DESKTOP_ENTRY}"

  if [[ "${EUID}" -eq 0 ]]; then
    rm -rf "${INSTALL_DIR}"
    rm -f "${BIN_LINK}" "${DESKTOP_ENTRY}"

    if [[ -f "/etc/udev/rules.d/99-novora-android.rules" ]]; then
      echo "Eliminando reglas udev (/etc/udev/rules.d/99-novora-android.rules)..."
      rm -f "/etc/udev/rules.d/99-novora-android.rules"
      if command -v udevadm >/dev/null 2>&1; then
        udevadm control --reload-rules || true
        udevadm trigger || true
      fi
    fi

    if command -v ufw >/dev/null 2>&1; then
      echo "Eliminando reglas de UFW de NOVORA-LINK..."
      ufw --force delete allow 27215/tcp >/dev/null 2>&1 || true
      ufw --force delete allow 27216/udp >/dev/null 2>&1 || true
    fi
    if command -v firewall-cmd >/dev/null 2>&1 && systemctl is-active firewalld >/dev/null 2>&1; then
      echo "Eliminando reglas de FirewallD de NOVORA-LINK..."
      firewall-cmd --remove-port=27215/tcp --remove-port=27216/udp --permanent >/dev/null 2>&1 || true
      firewall-cmd --reload >/dev/null 2>&1 || true
    fi
  elif [[ -d "${INSTALL_DIR}" || -f "/etc/udev/rules.d/99-novora-android.rules" ]]; then
    echo "[Aviso] Existen archivos o reglas de sistema (/opt/novora-link, udev o firewall). Ejecuta con sudo para eliminarlos por completo." >&2
  fi

  if command -v update-desktop-database >/dev/null 2>&1; then
    update-desktop-database -q || true
  fi
  echo "[OK] Desinstalación completada."
  exit 0
}

if [[ "${ACTION}" == "install-apk" ]]; then
  install_apk
fi

if [[ "${ACTION}" == "uninstall" ]]; then
  uninstall_app
fi

# Proceso de instalación
DEST="${USER_INSTALL_DIR}"
BIN="${USER_BIN_LINK}"
DESK="${USER_DESKTOP_ENTRY}"

if [[ "${TARGET_MODE}" == "system" ]]; then
  if [[ "${EUID}" -ne 0 ]]; then
    echo "[Error] La instalación del sistema requiere privilegios de root. Ejecuta con sudo." >&2
    exit 1
  fi
  DEST="${INSTALL_DIR}"
  BIN="${BIN_LINK}"
  DESK="${DESKTOP_ENTRY}"
fi

echo "============================================================"
echo " Instalando ${APP_NAME} en: ${DEST}"
echo "============================================================"

mkdir -p "${DEST}" "$(dirname "${BIN}")" "$(dirname "${DESK}")"

# Extraer payload embebido
PAYLOAD_LINE=$(awk '/^__PAYLOAD_ARCHIVE_BELOW__/ {print NR + 1; exit 0; }' "$0")
tail -n +"${PAYLOAD_LINE}" "$0" | tar -xz -C "${DEST}"

chmod +x "${DEST}/NOVORA-LINK.Linux" "${DEST}/novora-link.sh"
if [[ -f "${DEST}/Tools/LinkEngine/novora-linkengine-relay" ]]; then
  chmod +x "${DEST}/Tools/LinkEngine/novora-linkengine-relay"
fi

# Crear symlink
ln -sf "${DEST}/novora-link.sh" "${BIN}"

# Instalar reglas udev y cortafuegos en modo sistema
if [[ "${TARGET_MODE}" == "system" ]]; then
  if [[ -f "${DEST}/Assets/99-novora-android.rules" ]]; then
    echo "Instalando reglas udev para USB Android en /etc/udev/rules.d/..."
    cp -f "${DEST}/Assets/99-novora-android.rules" "/etc/udev/rules.d/99-novora-android.rules"
    chmod 644 "/etc/udev/rules.d/99-novora-android.rules"
    if command -v udevadm >/dev/null 2>&1; then
      udevadm control --reload-rules || true
      udevadm trigger || true
    fi
  fi
  if command -v ufw >/dev/null 2>&1 && ufw status 2>/dev/null | grep -qw "active"; then
    echo "Habilitando puertos en UFW para enlace LAN con Android..."
    ufw allow 27215/tcp comment "NOVORA-LINK Control" >/dev/null 2>&1 || true
    ufw allow 27216/udp comment "NOVORA-LINK Discovery" >/dev/null 2>&1 || true
  elif command -v firewall-cmd >/dev/null 2>&1 && systemctl is-active firewalld >/dev/null 2>&1; then
    echo "Habilitando puertos en FirewallD para enlace LAN con Android..."
    firewall-cmd --add-port=27215/tcp --add-port=27216/udp --permanent >/dev/null 2>&1 || true
    firewall-cmd --reload >/dev/null 2>&1 || true
  fi
fi

# Crear archivo .desktop
cat > "${DESK}" << DESK_EOF
[Desktop Entry]
Name=NOVORA-LINK
Comment=Conecta tu teléfono Android y PC con pantalla de baja latencia y control
Exec=${BIN}
Icon=${DEST}/Assets/NLAssetNovoraLogo.png
Terminal=false
Type=Application
Categories=Utility;RemoteAccess;Development;
StartupWMClass=NOVORA.Linux
DESK_EOF

chmod 644 "${DESK}"

echo "============================================================"
echo " [Éxito] ${APP_NAME} instalado correctamente!"
echo " Ejecutable: ${BIN}"
echo " Lanzador de escritorio: ${DESK}"
if [[ -f "${DEST}/Android/LinkControl.apk" ]]; then
  echo " Compañero Android listo en: ${DEST}/Android/LinkControl.apk"
  echo " (Puedes instalarlo en tu teléfono ejecutando: ${BIN} --install-apk)"
fi
echo "============================================================"
exit 0

__PAYLOAD_ARCHIVE_BELOW__
SH_EOF

# Adjuntar tarball al instalador .sh
cat "${TARBALL}" >> "${INSTALLER_SH}"
chmod +x "${INSTALLER_SH}"
sha256sum "${INSTALLER_SH}" | awk '{print $1}' > "${INSTALLER_SH}.sha256"
echo " -> ${INSTALLER_SH}"

# 6. Generar paquete Debian (.deb)
echo "[5/5] Creando paquete Debian (.deb)..."
DEB_PACKAGE_DIR="${STAGING_DIR}/deb"
rm -rf "${DEB_PACKAGE_DIR}"
mkdir -p "${DEB_PACKAGE_DIR}/control"
mkdir -p "${DEB_PACKAGE_DIR}/data/opt/novora-link"
mkdir -p "${DEB_PACKAGE_DIR}/data/usr/bin"
mkdir -p "${DEB_PACKAGE_DIR}/data/usr/share/applications"
mkdir -p "${DEB_PACKAGE_DIR}/data/usr/share/icons/hicolor/512x512/apps"

# Copiar datos a /opt/novora-link
cp -rf "${PUBLISH_DIR}/"* "${DEB_PACKAGE_DIR}/data/opt/novora-link/"

# Symlink en /usr/bin
ln -sf "/opt/novora-link/novora-link.sh" "${DEB_PACKAGE_DIR}/data/usr/bin/novora-link"

# Reglas udev para acceso USB/ADB a teléfonos Android sin root
if [[ -f "${LINUX_DIR}/Assets/99-novora-android.rules" ]]; then
  mkdir -p "${DEB_PACKAGE_DIR}/data/etc/udev/rules.d"
  cp -f "${LINUX_DIR}/Assets/99-novora-android.rules" "${DEB_PACKAGE_DIR}/data/etc/udev/rules.d/99-novora-android.rules"
fi

# Icono
if [[ -f "${LINUX_DIR}/Assets/NLAssetNovoraLogo.png" ]]; then
  cp -f "${LINUX_DIR}/Assets/NLAssetNovoraLogo.png" "${DEB_PACKAGE_DIR}/data/usr/share/icons/hicolor/512x512/apps/novora-link.png"
fi

# .desktop
cat > "${DEB_PACKAGE_DIR}/data/usr/share/applications/novora-link.desktop" << 'DESKTOP'
[Desktop Entry]
Name=NOVORA-LINK
Comment=Conecta tu teléfono Android y PC con pantalla de baja latencia y control
Exec=/usr/bin/novora-link
Icon=/usr/share/icons/hicolor/512x512/apps/novora-link.png
Terminal=false
Type=Application
Categories=Utility;RemoteAccess;Development;
StartupWMClass=NOVORA.Linux
DESKTOP

# Archivo de control
cat > "${DEB_PACKAGE_DIR}/control/control" << CTRL
Package: novora-link
Version: ${VERSION}
Section: utils
Priority: optional
Architecture: amd64
Maintainer: Aaron Yair Galarza Valdes <aaron@novora.dev>
Depends: libc6 (>= 2.31), libx11-6, ffmpeg
Recommends: adb | android-tools-adb, libsdl3-0
Description: NOVORA-LINK Linux Desktop Client
 Conecta tu telefono Android y PC con pantalla de ultra baja latencia,
 audio sincronizado, intercambio de archivos y control periferico.
 Incluye el paquete companero Android (LinkControl.apk) listo para desplegar.
CTRL

# postinst script
cat > "${DEB_PACKAGE_DIR}/control/postinst" << 'POSTINST'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q || true
fi
# Recargar reglas udev para que el teléfono Android sea visible por ADB sin root
if command -v udevadm >/dev/null 2>&1; then
  udevadm control --reload-rules || true
  udevadm trigger || true
fi
# Abrir puertos LAN de NOVORA-LINK (control 27215/tcp, descubrimiento 27216/udp)
if command -v ufw >/dev/null 2>&1 && ufw status 2>/dev/null | grep -qw active; then
  ufw allow 27215/tcp comment "NOVORA-LINK Control" >/dev/null 2>&1 || true
  ufw allow 27216/udp comment "NOVORA-LINK Discovery" >/dev/null 2>&1 || true
fi
echo "NOVORA-LINK instalado. Para instalar LINK Control en el telefono conectado por USB:"
echo "  novora-link --install-apk"
exit 0
POSTINST
chmod 755 "${DEB_PACKAGE_DIR}/control/postinst"

# postrm script
cat > "${DEB_PACKAGE_DIR}/control/postrm" << 'POSTRM'
#!/bin/sh
set -e
case "${1:-}" in
  remove|purge)
    if [ -f /etc/udev/rules.d/99-novora-android.rules ]; then
      rm -f /etc/udev/rules.d/99-novora-android.rules
    fi
    if command -v udevadm >/dev/null 2>&1; then
      udevadm control --reload-rules || true
      udevadm trigger || true
    fi
    if command -v ufw >/dev/null 2>&1; then
      ufw --force delete allow 27215/tcp >/dev/null 2>&1 || true
      ufw --force delete allow 27216/udp >/dev/null 2>&1 || true
    fi
    if command -v firewall-cmd >/dev/null 2>&1 && systemctl is-active firewalld >/dev/null 2>&1; then
      firewall-cmd --remove-port=27215/tcp --remove-port=27216/udp --permanent >/dev/null 2>&1 || true
      firewall-cmd --reload >/dev/null 2>&1 || true
    fi
    ;;
esac
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q || true
fi
exit 0
POSTRM
chmod 755 "${DEB_PACKAGE_DIR}/control/postrm"

DEB_OUTPUT="${OUTPUT_DIR}/novora-link_${VERSION}_amd64.deb"
python3 "${SCRIPT_DIR}/make_deb.py" \
  --control-dir "${DEB_PACKAGE_DIR}/control" \
  --data-dir "${DEB_PACKAGE_DIR}/data" \
  --output "${DEB_OUTPUT}"

sha256sum "${DEB_OUTPUT}" | awk '{print $1}' > "${DEB_OUTPUT}.sha256"
echo " -> ${DEB_OUTPUT}"

echo "============================================================"
echo " [ÉXITO] Paquetes de Linux generados:"
echo " 1. Tarball portable: ${TARBALL}"
echo " 2. Instalador universal: ${INSTALLER_SH}"
echo " 3. Paquete Debian: ${DEB_OUTPUT}"
echo "============================================================"
