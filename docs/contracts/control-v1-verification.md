# Universal LINK Control (`control-v1`) Verification Runbook

Canonical contract: [`docs/contracts/control-v1.json`](control-v1.json)

## 1. Cross-platform contract check (Node.js)

Runs on Windows, Linux, and macOS without SDKs:

```bash
node tests/Common/verify-control-v1-contract.mjs
```

Verifies `WINDOWS`, `LINUX`, `RUST`, `ANDROID`, and `RELAY` constants, ports (`27214` / `27215` / `27216` / `27184`), security invariants (`pair.lan` restricted to LAN, single-use pairing & `trust.enroll`, constant-time comparison, monotonic `request.Id`, `code == null` post-auth, active revocation check), LinkEngine v2 DATA constants (`NOVORA-LINK|2|DATA|ACK`), and Relay headers (`X-Novora-Host-Secret`, `__NOVORA_PEER_JOINED__`).

## 2. Windows (.NET)

```powershell
dotnet build tests/WINDOWS/NOVORA.Windows.Desktop.Tests/NOVORA.Windows.Desktop.Tests.csproj -c Release --no-restore -p:UseSharedCompilation=false
dotnet run --project tests/WINDOWS/NOVORA.Windows.Desktop.Tests/NOVORA.Windows.Desktop.Tests.csproj -c Release --no-build
```

*(If only .NET 11 runtime is installed locally, pass `--roll-forward Major` to `dotnet <dll>`.)*

## 3. Linux (.NET)

```bash
dotnet build tests/LINUX/NOVORA.Linux.VerificationTests/NOVORA.Linux.VerificationTests.csproj -c Release -p:UseSharedCompilation=false
dotnet run --project tests/LINUX/NOVORA.Linux.VerificationTests/NOVORA.Linux.VerificationTests.csproj -c Release --no-build
```

On Windows hosts, `NOVORA.Linux.csproj` skips `chmod 755` automatically (`Condition="'$(OS)' != 'Windows_NT'"`). The two native `.so` smoke checks (`libSDL3.so.0`, `libavutil.so`/`libavcodec.so`) require Linux.

## 4. Rust (run on Linux/CI or Windows with Rust toolchain installed)

```bash
cargo test --manifest-path src/RUST/Cargo.toml
cargo build --release --manifest-path src/RUST/Cargo.toml
```

New unit tests added in `src/RUST/src/control.rs`:
- `generates_6_digit_pairing_code` (full `000000..=999999` space)
- `constant_time_compare_checks_length_and_bytes`
- `snapshot_uses_canonical_audio_values` (`"Pc"` / `"Disabled"`)
- `setting_changes_enforce_revision_and_allowlists`

## 5. Refresh Knowledge Graph (where `graphify` CLI is installed)

```bash
graphify update .
```

## Known remaining parity gaps

- **`[GAP]` Rust Relay (`wss://`)**: `src/RUST/src/control.rs` does not yet connect to `src/RELAY` (`/host?code=...`, `X-Novora-Host-Secret`, `__NOVORA_PEER_JOINED__`). Requires adding a WebSocket client crate to `src/RUST/Cargo.toml` in an environment with `cargo`.
- **Rust secret storage**: `universal-trust.json` currently stores the TLS key and trusted device tokens in plaintext (unlike DPAPI on Windows and Keystore AES-GCM on Android).
- **Rust remote actions**: `capture`, `startRecording`, `stopRecording`, `file.pull.*`, `network.capabilities`/`mobileDataV1`, `network.policy`, `exin.start`, and `exin.synchronize` return explicit `success: false` messages until implemented.
- **Bundled Android APK manifest mismatch (separate release decision)**: `src/WINDOWS/Android/LinkControl.apk` has SHA-256 `7d6010014ceafcb92e1ac5e7b0f606dea666dc0fa21bd9a65277d65385948713` (signed by `META-INF/LINKCONT.RSA`), while `NLAndroidRelease.json` (`1.4.131`) and `SHA256SUMS.txt` declare `e73660346f0e558a6a13d2f0ddd95868b14a4ef3ea74072e11b27c613a2e0e88`.
