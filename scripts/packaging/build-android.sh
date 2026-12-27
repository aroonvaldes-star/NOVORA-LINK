#!/usr/bin/env bash
# ==============================================================================
# NOVORA-LINK: Build and package Android LINK Control APK
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "${SCRIPT_DIR}/../.." && pwd)"
OUTPUT_DIR="${ROOT_DIR}/artifacts/installers"
ANDROID_DIR="${ROOT_DIR}/src/ANDROID"
RELEASE_DIR="${ROOT_DIR}/artifacts/android-release"

mkdir -p "${OUTPUT_DIR}" "${RELEASE_DIR}"

VERSION=""
KEYSTORE_PATH=""
KEYSTORE_PASS=""
KEY_PASS=""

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
    --keystore)
      KEYSTORE_PATH="$2"
      shift 2
      ;;
    *)
      echo "Argumento desconocido: $1" >&2
      exit 1
      ;;
  esac
done

echo "============================================================"
echo " NOVORA-LINK: Empaquetador Android (LINK Control)"
echo "============================================================"

# Detectar toolchain local si existe
TOOLCHAIN_DIR="${HOME}/.local/share/novora-toolchain"
EXTRA_OPTS=()

if [[ -d "${TOOLCHAIN_DIR}/android-sdk" ]]; then
  echo "[Toolchain] Usando Android SDK local: ${TOOLCHAIN_DIR}/android-sdk"
  EXTRA_OPTS+=("-p:AndroidSdkDirectory=${TOOLCHAIN_DIR}/android-sdk")
fi
if [[ -d "${TOOLCHAIN_DIR}/jdk" ]]; then
  echo "[Toolchain] Usando JDK local: ${TOOLCHAIN_DIR}/jdk"
  EXTRA_OPTS+=("-p:JavaSdkDirectory=${TOOLCHAIN_DIR}/jdk")
fi

# Detectar versión si no se especificó
if [[ -z "${VERSION}" ]]; then
  if grep -q "<ApplicationDisplayVersion>" "${ANDROID_DIR}/NLProjectAndroid.csproj"; then
    VERSION=$(grep -oPm1 "(?<=<ApplicationDisplayVersion>)[^<]+" "${ANDROID_DIR}/NLProjectAndroid.csproj")
  else
    VERSION="1.4.128"
  fi
fi
echo "[Versión] LINK Control: ${VERSION}"

# Compilar proyecto Android
echo "[Build] Compilando APK en modo Release..."
dotnet build "${ANDROID_DIR}/NLProjectAndroid.csproj" \
  -c Release \
  -r android-arm64 \
  "${EXTRA_OPTS[@]}"

# Ubicar APK generado
BIN_ARM64="${ANDROID_DIR}/bin/Release/net10.0-android/android-arm64"
CANDIDATE_APK=""

for name in "LinkControl.apk" "com.linkcontrol.novora-Signed.apk" "com.linkcontrol.novora.apk"; do
  if [[ -f "${BIN_ARM64}/${name}" ]]; then
    CANDIDATE_APK="${BIN_ARM64}/${name}"
    break
  fi
done

if [[ -z "${CANDIDATE_APK}" ]]; then
  echo "[Error] No se encontró el APK generado en ${BIN_ARM64}" >&2
  exit 1
fi

echo "[Encontrado] APK: ${CANDIDATE_APK}"

# Copiar a artifacts canónicos
DEST_APK="${RELEASE_DIR}/LinkControl.apk"
cp -f "${CANDIDATE_APK}" "${DEST_APK}"

# Calcular SHA-256
SHA256=$(sha256sum "${DEST_APK}" | awk '{print $1}')
echo "[SHA-256] ${SHA256}"

# Generar descriptor JSON
DESCRIPTOR="${RELEASE_DIR}/NLAndroidRelease.json"
cat > "${DESCRIPTOR}" <<JSON
{
  "SchemaVersion": 1,
  "PackageId": "com.linkcontrol.novora",
  "VersionCode": 128,
  "VersionName": "${VERSION}",
  "MinSdk": 30,
  "ControlProtocol": 1,
  "PcSeries": "1.4",
  "Sha256": "${SHA256^^}"
}
JSON

echo "${SHA256,,}  LinkControl.apk" > "${RELEASE_DIR}/SHA256SUMS.txt"

# Copiar a salida de instaladores para distribución directa
INSTALLER_APK="${OUTPUT_DIR}/LinkControl-${VERSION}.apk"
cp -f "${DEST_APK}" "${INSTALLER_APK}"
echo "${SHA256,,}  LinkControl-${VERSION}.apk" > "${INSTALLER_APK}.sha256"

echo "============================================================"
echo " [ÉXITO] APK de Android generado:"
echo " -> ${DEST_APK}"
echo " -> ${INSTALLER_APK}"
echo " -> SHA-256: ${SHA256}"
echo "============================================================"
