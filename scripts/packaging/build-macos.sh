#!/usr/bin/env bash
# ==============================================================================
# NOVORA-LINK: Build and package macOS Client (.app bundle, .zip and .dmg)
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../.." && pwd)"
APPLE_DIR="${ROOT_DIR}/src/APPLE"
LINUX_DIR="${ROOT_DIR}/src/LINUX"
OUTPUT_DIR="${ROOT_DIR}/artifacts/installers"
ANDROID_DIR="${ROOT_DIR}/artifacts/android-release"

VERSION="1.4.0"
BUNDLE_APK=""
ARCH="osx-arm64"
ALLOW_MISSING_RELAY="false"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version)
      VERSION="$2"
      shift 2
      ;;
    --arch)
      ARCH="$2"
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
    --allow-missing-relay)
      ALLOW_MISSING_RELAY="true"
      shift
      ;;
    *)
      echo "Argumento desconocido: $1" >&2
      exit 1
      ;;
  esac
done

case "${ARCH}" in
  osx-arm64)
    RUST_TARGET="aarch64-apple-darwin"
    ;;
  osx-x64)
    RUST_TARGET="x86_64-apple-darwin"
    ;;
  *)
    echo "Arquitectura macOS no soportada: ${ARCH} (usa osx-arm64 u osx-x64)" >&2
    exit 1
    ;;
esac

PUBLISH_DIR="${ROOT_DIR}/artifacts/publish/${ARCH}"
STAGING_DIR="${ROOT_DIR}/artifacts/staging/macos-${ARCH}"
mkdir -p "${OUTPUT_DIR}" "${PUBLISH_DIR}" "${STAGING_DIR}"

write_sha256() {
  local file="$1"
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "${file}" | awk '{print $1}' > "${file}.sha256"
  else
    shasum -a 256 "${file}" | awk '{print $1}' > "${file}.sha256"
  fi
}

generate_icns() {
  local png_src="$1"
  local icns_dst="$2"
  local iconset_dir="${STAGING_DIR}/novora.iconset"
  rm -rf "${iconset_dir}"
  mkdir -p "${iconset_dir}"

  sips -z 16 16     "${png_src}" --out "${iconset_dir}/icon_16x16.png" >/dev/null
  sips -z 32 32     "${png_src}" --out "${iconset_dir}/icon_16x16@2x.png" >/dev/null
  sips -z 32 32     "${png_src}" --out "${iconset_dir}/icon_32x32.png" >/dev/null
  sips -z 64 64     "${png_src}" --out "${iconset_dir}/icon_32x32@2x.png" >/dev/null
  sips -z 128 128   "${png_src}" --out "${iconset_dir}/icon_128x128.png" >/dev/null
  sips -z 256 256   "${png_src}" --out "${iconset_dir}/icon_128x128@2x.png" >/dev/null
  sips -z 256 256   "${png_src}" --out "${iconset_dir}/icon_256x256.png" >/dev/null
  sips -z 512 512   "${png_src}" --out "${iconset_dir}/icon_256x256@2x.png" >/dev/null
  sips -z 512 512   "${png_src}" --out "${iconset_dir}/icon_512x512.png" >/dev/null
  sips -z 1024 1024 "${png_src}" --out "${iconset_dir}/icon_512x512@2x.png" >/dev/null

  iconutil -c icns "${iconset_dir}" -o "${icns_dst}"
  rm -rf "${iconset_dir}"
}

echo "============================================================"
echo " NOVORA-LINK: Empaquetador macOS (${ARCH} / ${RUST_TARGET})"
echo " Versión: ${VERSION}"
echo "============================================================"

# 1. Compilar LinkRelay nativo para macOS cuando se ejecuta en Darwin
RELAY_BIN="${LINUX_DIR}/LinkRelay/target/${RUST_TARGET}/release/novora-linkengine-relay"
if [[ "$(uname -s)" == "Darwin" ]] && command -v cargo >/dev/null 2>&1; then
  echo "[1/5] Compilando LinkRelay Rust (${RUST_TARGET})..."
  cargo build --release --locked --target "${RUST_TARGET}" --manifest-path "${LINUX_DIR}/LinkRelay/Cargo.toml"
else
  echo "[1/5] Omitiendo compilación local de LinkRelay (requiere macOS + cargo; se incluirá si ya existe)."
fi

# 2. Publicar binarios self-contained para macOS
echo "[2/5] Publicando binarios .NET 8 (${ARCH})..."
rm -rf "${PUBLISH_DIR}"
mkdir -p "${PUBLISH_DIR}"
dotnet publish "${APPLE_DIR}/NOVORA.Apple.csproj" \
  -c Release \
  -r "${ARCH}" \
  --self-contained true \
  -p:Version="${VERSION}" \
  -o "${PUBLISH_DIR}"

# 3. Ensamblar estructura .app bundle
APP_BUNDLE="${STAGING_DIR}/NOVORA-LINK.app"
rm -rf "${APP_BUNDLE}"
mkdir -p "${APP_BUNDLE}/Contents/MacOS/Tools/LinkEngine"
mkdir -p "${APP_BUNDLE}/Contents/Frameworks"
mkdir -p "${APP_BUNDLE}/Contents/Resources"
mkdir -p "${APP_BUNDLE}/Contents/SharedSupport/Android"
mkdir -p "${APP_BUNDLE}/Contents/SharedSupport/Legal"

echo "[3/5] Ensamblando NOVORA-LINK.app..."
cp -rf "${PUBLISH_DIR}/"* "${APP_BUNDLE}/Contents/MacOS/"
chmod +x "${APP_BUNDLE}/Contents/MacOS/NOVORA-LINK.macOS" || true

# Copiar LinkRelay nativo (obligatorio salvo --allow-missing-relay)
if [[ -f "${RELAY_BIN}" ]]; then
  cp -f "${RELAY_BIN}" "${APP_BUNDLE}/Contents/MacOS/Tools/LinkEngine/novora-linkengine-relay"
  chmod 755 "${APP_BUNDLE}/Contents/MacOS/Tools/LinkEngine/novora-linkengine-relay"
elif [[ "${ALLOW_MISSING_RELAY}" == "true" ]]; then
  echo "[Warn] Omitiendo novora-linkengine-relay faltante (${RELAY_BIN}) por --allow-missing-relay." >&2
else
  echo "[Error] No se encontró novora-linkengine-relay en: ${RELAY_BIN}" >&2
  echo "        Compílalo en macOS con cargo (target ${RUST_TARGET}) o pasa --allow-missing-relay explícitamente." >&2
  exit 1
fi

# Copiar Info.plist y ajustar versión de forma portable (plutil en Darwin o python3/plistlib)
if [[ -f "${APPLE_DIR}/Info.plist" ]]; then
  cp -f "${APPLE_DIR}/Info.plist" "${APP_BUNDLE}/Contents/Info.plist"
  if [[ "$(uname -s)" == "Darwin" ]] && command -v plutil >/dev/null 2>&1; then
    plutil -replace CFBundleVersion -string "${VERSION}" "${APP_BUNDLE}/Contents/Info.plist"
    plutil -replace CFBundleShortVersionString -string "${VERSION}" "${APP_BUNDLE}/Contents/Info.plist"
  elif command -v python3 >/dev/null 2>&1; then
    python3 - "${APP_BUNDLE}/Contents/Info.plist" "${VERSION}" << 'PY_EOF'
import plistlib
import sys

plist_path, version = sys.argv[1], sys.argv[2]
with open(plist_path, "rb") as f:
    data = plistlib.load(f)
data["CFBundleVersion"] = version
data["CFBundleShortVersionString"] = version
with open(plist_path, "wb") as f:
    plistlib.dump(data, f, sort_keys=False)
PY_EOF
  else
    echo "[Error] Se requiere 'plutil' (macOS) o 'python3' para actualizar CFBundleVersion/CFBundleShortVersionString en Info.plist." >&2
    exit 1
  fi
fi

# Integrar icono .icns real (priorizar src/APPLE/novora.icns; generar en Darwin si no existe)
ICON_ICNS="${APPLE_DIR}/novora.icns"
ICON_PNG="${LINUX_DIR}/Assets/NLAssetNovoraLogo.png"
if [[ -f "${ICON_ICNS}" ]]; then
  cp -f "${ICON_ICNS}" "${APP_BUNDLE}/Contents/Resources/novora.icns"
elif [[ "$(uname -s)" == "Darwin" ]] && [[ -f "${ICON_PNG}" ]] && command -v sips >/dev/null 2>&1 && command -v iconutil >/dev/null 2>&1; then
  generate_icns "${ICON_PNG}" "${APP_BUNDLE}/Contents/Resources/novora.icns"
else
  echo "[Error] No se encontró ${ICON_ICNS} y no es posible generar novora.icns sin macOS (sips + iconutil)." >&2
  exit 1
fi

# Integrar libSDL3.0.dylib si existe (solo SDL3, licencia zlib; ffmpeg/adb siguen vía Homebrew)
if [[ "$(uname -s)" == "Darwin" ]]; then
  SDL3_CANDIDATE=""
  for dir in "${SDL3_DYLIB_DIR:-}" "/opt/homebrew/opt/sdl3/lib" "/opt/homebrew/lib" "/usr/local/opt/sdl3/lib" "/usr/local/lib"; do
    if [[ -n "${dir}" && -f "${dir}/libSDL3.0.dylib" ]]; then
      SDL3_CANDIDATE="${dir}/libSDL3.0.dylib"
      break
    elif [[ -n "${dir}" && -f "${dir}/libSDL3.dylib" ]]; then
      SDL3_CANDIDATE="${dir}/libSDL3.dylib"
      break
    fi
  done
  if [[ -n "${SDL3_CANDIDATE}" ]]; then
    cp -fL "${SDL3_CANDIDATE}" "${APP_BUNDLE}/Contents/Frameworks/libSDL3.0.dylib"
    chmod 755 "${APP_BUNDLE}/Contents/Frameworks/libSDL3.0.dylib"
    echo " -> SDL3 embebida: ${SDL3_CANDIDATE}"
  fi
fi

# Integrar compañero Android (LinkControl.apk)
if [[ -n "${BUNDLE_APK}" && -f "${BUNDLE_APK}" ]]; then
  cp -f "${BUNDLE_APK}" "${APP_BUNDLE}/Contents/SharedSupport/Android/LinkControl.apk"
elif [[ -f "${ANDROID_DIR}/LinkControl.apk" ]]; then
  cp -f "${ANDROID_DIR}/LinkControl.apk" "${APP_BUNDLE}/Contents/SharedSupport/Android/LinkControl.apk"
  if [[ -f "${ANDROID_DIR}/NLAndroidRelease.json" ]]; then
    cp -f "${ANDROID_DIR}/NLAndroidRelease.json" "${APP_BUNDLE}/Contents/SharedSupport/Android/NLAndroidRelease.json"
  fi
fi

# Copiar licencias y avisos legales
if [[ -d "${ROOT_DIR}/Legal" ]]; then
  cp -rf "${ROOT_DIR}/Legal/"* "${APP_BUNDLE}/Contents/SharedSupport/Legal/" || true
fi
if [[ -f "${LINUX_DIR}/LinkRelay/tcp_ip-LICENSE.txt" ]]; then
  cp -f "${LINUX_DIR}/LinkRelay/tcp_ip-LICENSE.txt" "${APP_BUNDLE}/Contents/SharedSupport/Legal/tcp_ip-LICENSE.txt"
fi
for lic in "LICENSE" "LICENSE.en.md" "NOTICE" "PRIVACY.md" "TRADEMARKS.md"; do
  if [[ -f "${ROOT_DIR}/${lic}" ]]; then
    cp -f "${ROOT_DIR}/${lic}" "${APP_BUNDLE}/Contents/SharedSupport/Legal/${lic}"
  fi
done

# Firma ad-hoc obligatoria en Apple Silicon para evitar rechazo del sistema por firma ausente
if [[ "$(uname -s)" == "Darwin" ]] && command -v codesign >/dev/null 2>&1; then
  echo " -> Firmando bundle ad-hoc con codesign..."
  codesign --force --deep --sign - "${APP_BUNDLE}"
fi

# 4. Empaquetar en .zip preservando symlinks y permisos
echo "[4/5] Creando archivo distribuible .zip..."
ZIP_OUTPUT="${OUTPUT_DIR}/NOVORA-LINK-${VERSION}-macOS-${ARCH}.zip"
rm -f "${ZIP_OUTPUT}"
(cd "${STAGING_DIR}" && zip -r -y -q "${ZIP_OUTPUT}" "NOVORA-LINK.app")
write_sha256 "${ZIP_OUTPUT}"
echo " -> ${ZIP_OUTPUT}"

# 5. Generar DMG con acceso directo a /Applications si hdiutil está disponible
echo "[5/5] Generando instalador DMG..."
DMG_OUTPUT="${OUTPUT_DIR}/NOVORA-LINK-${VERSION}-macOS-${ARCH}.dmg"
rm -f "${DMG_OUTPUT}"

if command -v hdiutil >/dev/null 2>&1; then
  DMG_STAGE="${STAGING_DIR}/dmg-root"
  rm -rf "${DMG_STAGE}"
  mkdir -p "${DMG_STAGE}"
  cp -a "${APP_BUNDLE}" "${DMG_STAGE}/NOVORA-LINK.app"
  ln -s /Applications "${DMG_STAGE}/Applications"
  hdiutil create -volname "NOVORA-LINK" -srcfolder "${DMG_STAGE}" -ov -format UDZO "${DMG_OUTPUT}"
  rm -rf "${DMG_STAGE}"
  write_sha256 "${DMG_OUTPUT}"
  echo " -> DMG generado con hdiutil: ${DMG_OUTPUT}"
else
  echo "[Info] hdiutil no está disponible; no se generó DMG. El paquete distribuible es ${ZIP_OUTPUT}"
fi

echo "============================================================"
echo " [ÉXITO] Paquete macOS (${ARCH}) listo en: ${OUTPUT_DIR}"
echo "============================================================"
