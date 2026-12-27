#!/usr/bin/env bash
# ==============================================================================
# NOVORA-LINK: Master Multi-Platform Installer Builder
# Genera los instaladores para Android y PC (Windows, Linux, macOS)
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
PACKAGING_DIR="${SCRIPT_DIR}/packaging"
OUTPUT_DIR="${ROOT_DIR}/artifacts/installers"

mkdir -p "${OUTPUT_DIR}"

VERSION="1.4.0"
ANDROID_VERSION="1.4.128"
TARGET_PLATFORM="all"

while [[ $# -gt 0 ]]; do
  case "$1" in
    --platform)
      TARGET_PLATFORM="$2"
      shift 2
      ;;
    --version)
      VERSION="$2"
      shift 2
      ;;
    --android-version)
      ANDROID_VERSION="$2"
      shift 2
      ;;
    --output-dir)
      OUTPUT_DIR="$2"
      shift 2
      ;;
    --help|-h)
      cat << HELP_TXT
Uso: $0 [OPCIONES]

Opciones:
  --platform <all|linux|android|macos|windows>  Plataforma objetivo (default: all)
  --version <versión>                           Versión de escritorio (default: 1.4.0)
  --android-version <versión>                   Versión de Android (default: 1.4.128)
  --output-dir <directorio>                     Directorio de salida (default: artifacts/installers)
  --help, -h                                    Muestra esta ayuda
HELP_TXT
      exit 0
      ;;
    *)
      echo "Argumento desconocido: $1" >&2
      exit 1
      ;;
  esac
done

echo "============================================================"
echo " NOVORA-LINK: Compilación y Empaquetado Multiplataforma"
echo " Versión Desktop: ${VERSION} | Versión Android: ${ANDROID_VERSION}"
echo " Objetivo: ${TARGET_PLATFORM}"
echo " Directorio de salida: ${OUTPUT_DIR}"
echo "============================================================"

# 1. Android siempre se compila primero para que los instaladores de PC
# incluyan el APK integrado y actualizado.
if [[ "${TARGET_PLATFORM}" == "all" || "${TARGET_PLATFORM}" == "android" || "${TARGET_PLATFORM}" == "linux" || "${TARGET_PLATFORM}" == "macos" || "${TARGET_PLATFORM}" == "windows" ]]; then
  echo ""
  echo ">>> [Fase 1/4] Compilando e integrando compañero Android (LINK Control)..."
  if "${PACKAGING_DIR}/build-android.sh" --version "${ANDROID_VERSION}" --output-dir "${OUTPUT_DIR}"; then
    echo "[OK] Compañero Android compilado y firmado."
  else
    echo "[AVISO] Compilación de Android omitida o fallida. Continuando con binarios existentes..."
  fi
fi

# 2. Linux
if [[ "${TARGET_PLATFORM}" == "all" || "${TARGET_PLATFORM}" == "linux" ]]; then
  echo ""
  echo ">>> [Fase 2/4] Compilando y empaquetando para Linux (x64)..."
  "${PACKAGING_DIR}/build-linux.sh" --version "${VERSION}" --output-dir "${OUTPUT_DIR}"
fi

# 3. macOS
if [[ "${TARGET_PLATFORM}" == "all" || "${TARGET_PLATFORM}" == "macos" ]]; then
  echo ""
  echo ">>> [Fase 3/4] Compilando y empaquetando para macOS (arm64 + x64)..."
  "${PACKAGING_DIR}/build-macos.sh" --version "${VERSION}" --output-dir "${OUTPUT_DIR}" --arch "osx-arm64"
  "${PACKAGING_DIR}/build-macos.sh" --version "${VERSION}" --output-dir "${OUTPUT_DIR}" --arch "osx-x64"
fi

# 4. Windows (solo si estamos en Windows o se solicitó explícitamente en entorno compatible)
if [[ "${TARGET_PLATFORM}" == "all" || "${TARGET_PLATFORM}" == "windows" ]]; then
  echo ""
  echo ">>> [Fase 4/4] Verificando empaquetado para Windows..."
  if command -v pwsh >/dev/null 2>&1 && [[ -n "${OS:-}" && "${OS}" == "Windows_NT" ]]; then
    pwsh -File "${PACKAGING_DIR}/build-windows.ps1" -Version "${VERSION}" -OutputDir "${OUTPUT_DIR}"
  else
    echo "[Nota] El instalador de Windows (Inno Setup .exe) se genera nativamente en Windows o en GitHub Actions CI."
    echo "       (Script preparado en: scripts/packaging/build-windows.ps1)"
  fi
fi

# 5. Generar archivo consolidado de sumas SHA256
echo ""
echo ">>> Consolidando sumas de verificación SHA-256..."
HASH_FILE="${OUTPUT_DIR}/SHA256SUMS.txt"
rm -f "${HASH_FILE}"

cd "${OUTPUT_DIR}"
for f in *.apk *.tar.gz *.deb *.sh *.dmg *.zip *.exe; do
  if [[ -f "$f" ]]; then
    sha256sum "$f" >> "${HASH_FILE}"
  fi
done

echo ""
echo "============================================================"
echo " [RESUMEN FINAL] Instaladores generados exitosamente en:"
echo " ${OUTPUT_DIR}"
echo "============================================================"
if [[ -f "${HASH_FILE}" ]]; then
  cat "${HASH_FILE}"
fi
echo "============================================================"
