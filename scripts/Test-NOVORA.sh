#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
CONFIGURATION="Release"
PLATFORM="auto"
EXTRA_ARGS=()

while [[ $# -gt 0 ]]; do
  case "$1" in
    --configuration|-c)
      [[ $# -ge 2 ]] || { echo "Missing value for $1" >&2; exit 2; }
      CONFIGURATION="$2"
      shift 2
      ;;
    --platform|-p)
      [[ $# -ge 2 ]] || { echo "Missing value for $1" >&2; exit 2; }
      PLATFORM="$2"
      shift 2
      ;;
    --skip-native|--native-only|--list)
      EXTRA_ARGS+=("$1")
      shift
      ;;
    --suite|--filter)
      [[ $# -ge 2 ]] || { echo "Missing value for $1" >&2; exit 2; }
      EXTRA_ARGS+=("$1" "$2")
      shift 2
      ;;
    *)
      EXTRA_ARGS+=("$1")
      shift
      ;;
  esac
done

if [[ "$PLATFORM" == "auto" ]]; then
  case "$(uname -s)" in
    Darwin) PLATFORM="apple" ;;
    Linux)  PLATFORM="linux" ;;
    *)      PLATFORM="windows-core" ;;
  esac
fi

if [[ "$(uname -s)" == "Linux" && -z "${DISPLAY:-}" && -z "${WAYLAND_DISPLAY:-}" ]]; then
  export SDL_VIDEO_DRIVER="${SDL_VIDEO_DRIVER:-dummy}"
  export SDL_AUDIO_DRIVER="${SDL_AUDIO_DRIVER:-dummy}"
fi

DOTNET_BIN="${DOTNET_BIN:-dotnet}"
if ! "$DOTNET_BIN" --list-runtimes 2>/dev/null | grep -q 'Microsoft.NETCore.App 8\.'; then
  if [[ -x /usr/bin/dotnet ]] && /usr/bin/dotnet --list-runtimes 2>/dev/null | grep -q 'Microsoft.NETCore.App 8\.'; then
    export DOTNET_ROOT=/usr/lib64/dotnet
    DOTNET_BIN=/usr/bin/dotnet
  fi
fi

run_project() {
  local csproj="$1"
  echo ">>> Running $(basename "$csproj" .csproj) ($CONFIGURATION)"
  if [[ ${#EXTRA_ARGS[@]} -gt 0 ]]; then
    "$DOTNET_BIN" run --project "$csproj" -c "$CONFIGURATION" --verbosity quiet -- "${EXTRA_ARGS[@]}"
  else
    "$DOTNET_BIN" run --project "$csproj" -c "$CONFIGURATION" --verbosity quiet
  fi
}

case "$PLATFORM" in
  linux)
    run_project "$REPO_ROOT/tests/LINUX/NOVORA.Linux.VerificationTests/NOVORA.Linux.VerificationTests.csproj"
    ;;
  apple|macos)
    run_project "$REPO_ROOT/tests/APPLE/NOVORA.Apple.VerificationTests/NOVORA.Apple.VerificationTests.csproj"
    ;;
  windows-core)
    run_project "$REPO_ROOT/tests/WINDOWS/NOVORA.Windows.Core.Tests/NOVORA.Windows.Core.Tests.csproj"
    ;;
  all)
    run_project "$REPO_ROOT/tests/WINDOWS/NOVORA.Windows.Core.Tests/NOVORA.Windows.Core.Tests.csproj"
    run_project "$REPO_ROOT/tests/LINUX/NOVORA.Linux.VerificationTests/NOVORA.Linux.VerificationTests.csproj"
    run_project "$REPO_ROOT/tests/APPLE/NOVORA.Apple.VerificationTests/NOVORA.Apple.VerificationTests.csproj"
    ;;
  *)
    echo "Unknown platform: $PLATFORM (expected: auto, linux, apple, windows-core, all)" >&2
    exit 2
    ;;
esac
