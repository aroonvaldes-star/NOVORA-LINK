#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
cargo build --release --target x86_64-unknown-linux-gnu
echo "Linux binary ready: src/UNIVERSAL/target/x86_64-unknown-linux-gnu/release/novora-link"
