#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export CC_x86_64_pc_windows_gnu=x86_64-w64-mingw32-gcc
export AR_x86_64_pc_windows_gnu=x86_64-w64-mingw32-ar
export CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER=x86_64-w64-mingw32-gcc
cargo build --release --target x86_64-pc-windows-gnu
echo "Windows binary ready: src/UNIVERSAL/target/x86_64-pc-windows-gnu/release/novora-link.exe"
