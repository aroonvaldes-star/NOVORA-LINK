# NOVORA — Avisos de Terceros

**Actualizado:** 27 de octubre de 2026

**Alcance:** árbol de `NOVORA-LINK` 1.4 y binarios distribuidos por el
instalador.

Este documento identifica los componentes de terceros integrados o
utilizados por NOVORA-LINK. NOVORA no reclama propiedad sobre ellos y
conserva sus licencias, avisos y atribuciones.

## 1. Inventario de componentes distribuidos

| Componente | Versión / procedencia | Autor / proyecto | Licencia | Texto |
|---|---|---|---|---|
| QRCoder | 1.8.1 | Raffael Herrmann, Shane Krueger | MIT | `Legal/LICENSES/MIT.txt` |
| Avalonia (`Avalonia`, `Avalonia.Desktop`, `Avalonia.Themes.Fluent`) | 11.2.3 | AvaloniaUI OÜ y colaboradores | MIT | `Legal/LICENSES/MIT.txt` |
| Microsoft.Extensions.Logging.Abstractions | 8.0.2 | Microsoft Corporation | MIT | `Legal/LICENSES/MIT.txt` |
| System.Security.Cryptography.ProtectedData | 8.0.0 | Microsoft Corporation | MIT | `Legal/LICENSES/MIT.txt` |
| .NET Runtime | 8.0 / 10.0 | .NET Foundation, Microsoft | MIT | `Legal/LICENSES/MIT.txt` |
| tcp_ip | 0.2.2, rev. `6ebaaad5b7379dba266fd36b3726798f70e57810` | rustp2p | Apache-2.0 | `Legal/LICENSES/Apache-2.0.txt` |
| tokio | 1.53.2 (resuelto en `Cargo.lock`; `Cargo.toml` declara 1.42) | Tokio Contributors | MIT | `Legal/LICENSES/MIT.txt` |
| serde | 1.0.229 | Serde Contributors | MIT OR Apache-2.0 | `Legal/LICENSES/MIT.txt`, `Legal/LICENSES/Apache-2.0.txt` |
| serde_json | 1.0.154 | Serde Contributors | MIT OR Apache-2.0 | `Legal/LICENSES/MIT.txt`, `Legal/LICENSES/Apache-2.0.txt` |
| bytes | 1.12.1 | Alice Ryhl, Carl Lerche, Sean McArthur | MIT | `Legal/LICENSES/MIT.txt` |
| FFmpeg | `n8.1.2-52-g5a03dfa0f6-20260913` (build BtbN `win64-lgpl-shared`) | FFmpeg project | LGPL-3.0 | `Legal/LICENSES/LGPL-3.0.txt` |
| dav1d | 1.5.3 (enlazado estáticamente en el build de FFmpeg) | VideoLAN y autores de dav1d | BSD-2-Clause | `Legal/LICENSES/BSD-2-Clause-dav1d.txt` |
| Android Debug Bridge (ADB) | AOSP `platform-tools` (`adb.exe`, `AdbWinApi.dll`, `AdbWinUsbApi.dll`) | Android Open Source Project | Apache-2.0 | `Legal/LICENSES/Apache-2.0.txt` |
| SDL3 | 3.4.12 | Sam Lantinga / SDL Contributors | zlib | `Legal/LICENSES/Zlib.txt` |

## 2. Componentes históricos

| Componente | Estado | Autor | Licencia |
|---|---|---|---|
| scrcpy | Ya no se distribuye; se conserva el reconocimiento por procedencia histórica | Genymobile / Romain Vimont | Apache-2.0 |
| Gnirehtet | Relay derivado sustituido por `NovoraRelay`; ya no se distribuye | Genymobile | Apache-2.0 |

El reconocimiento histórico no implica que esos componentes formen parte
de las versiones actuales ni que sus autores respalden NOVORA.

## 3. Herramientas de compilación

Las siguientes herramientas se usan para compilar o empaquetar, pero no se
distribuyen como parte del producto:

- Inno Setup 6/7 — Inno Setup License.
- GitHub Actions, CodeQL, DevSkim, SecurityCodeScan, Codacy.
- Rust toolchain y Cargo.
- .NET SDK y workload de Android.
- PowerShell y Python (scripts de verificación).

## 4. Cumplimiento por licencia

### 4.1 Apache-2.0

Aplica a `tcp_ip`, ADB y componentes históricos. Se conserva el texto
íntegro de la licencia y los avisos de copyright. La licencia no concede
derechos sobre las marcas de los licenciantes.

### 4.2 MIT

Aplica a QRCoder, Avalonia 11.2.3, paquetes de Microsoft, .NET, tokio, serde y bytes. Se
conservan el aviso de copyright y el texto de la licencia.

### 4.3 zlib

Aplica a SDL3. Se conserva el aviso de copyright y se prohíbe presentar
versiones alteradas como originales.

### 4.4 LGPL-3.0 (FFmpeg)

FFmpeg se distribuye como bibliotecas compartidas (`avcodec-62.dll`,
`avutil-60.dll`, `swresample-6.dll`) cargadas dinámicamente. El build es
LGPLv3 (`--enable-version3`, sin `--enable-gpl`).

Medidas de cumplimiento:

- Texto íntegro de la LGPL-3.0 en `Legal/LICENSES/LGPL-3.0.txt` y en
  `src/WINDOWS/Tools/FFmpeg-LICENSE.txt`.
- Manifiesto y configuración del build en
  `src/WINDOWS/Tools/FFmpeg-build.json`.
- Código fuente correspondiente incluido en el instalador como
  `Tools\Legal\Sources\ffmpeg-8.1.2-5a03dfa0f6.tar.gz` (o archivo upstream indicado en `FFmpeg-build.json`).
- Fuente upstream:
  https://github.com/FFmpeg/FFmpeg/tree/5a03dfa0f6
- Recetas del proveedor:
  https://github.com/BtbN/FFmpeg-Builds
- Las DLL son reemplazables por el usuario sin recompilar NOVORA-LINK.

Si en el futuro se modifica FFmpeg, deberá publicarse el código fuente
modificado conforme a la LGPL-3.0.

### 4.5 ADB

Se distribuyen `adb.exe`, `AdbWinApi.dll` y `AdbWinUsbApi.dll` provenientes
de AOSP. Se conserva el texto Apache-2.0 y la atribución al Android Open
Source Project. ADB se usa únicamente para funciones de desarrollo y
conexión autorizada.

### 4.6 BSD-2-Clause y bibliotecas estáticas integradas en FFmpeg (`5a03dfa0f6`)

dav1d 1.5.3 se enlaza estáticamente dentro de `avcodec-62.dll` al compilar
con `--enable-libdav1d`. Se conserva el aviso de copyright de VideoLAN y el
texto íntegro de la licencia BSD-2-Clause. Las fuentes de dav1d están
disponibles en https://code.videolan.org/videolan/dav1d.

Conforme a `src/WINDOWS/Tools/FFmpeg-build.json` (`n8.1.2-52-g5a03dfa0f6-20260913`),
el build LGPLv3 de BtbN enlaza estáticamente las siguientes bibliotecas de terceros
compatibles con LGPLv3: `libdav1d`, `libaom`, `librav1e`, `libsvtav1`, `libvpx`,
`libopenh264` (BSD-2-Clause), `libopus`, `libvorbis`, `libmp3lame` (LGPL), `libtwolame` (LGPL),
`libopencore-amrnb`/`libopencore-amrwb` (Apache-2.0), `libsoxr` (LGPL), `libtheora` (BSD),
`libwebp`, `libjxl` (BSD-3-Clause), `libopenjpeg` (BSD-2-Clause), `librsvg` (LGPL),
`libass` (ISC), `libharfbuzz` (MIT), `libfreetype` (FTL), `libfribidi` (LGPL),
`fontconfig` (MIT-style), `libxml2` (MIT), `libvmaf` (BSD-2-Clause-Patent),
`libplacebo` (LGPL), `libshaderc` (Apache-2.0), `vulkan` (Apache-2.0), `libvpl` (MIT),
`ffnvcodec` (MIT), `amf` (MIT), `zlib` (zlib), `lzma`/`xz` (0BSD/Public Domain),
`gmp` (LGPLv3), `libsrt` (MPL-2.0), `librist` (BSD-2-Clause), `libssh` (LGPL),
`libzmq` (MPL-2.0), `openal-soft` (LGPL), `libzimg` (WTFPL), `libzvbi` (LGPL),
`libbluray` (LGPL), `libgme` (LGPL), `libopenmpt` (BSD-3-Clause), `libsnappy` (BSD-3-Clause),
`chromaprint` (MIT), `libkvazaar` (BSD-3-Clause), `libuavs3d` (BSD-3-Clause),
`libvvenc` (BSD-3-Clause), `liboapv` (BSD-3-Clause), `liblcevc-dec` (BSD-3-Clause),
`libaribb24`/`libaribcaption` (LGPL/MIT) e `iconv` (LGPL).
Sus recetas exactas y textos de licencia del build están publicados en
https://github.com/BtbN/FFmpeg-Builds y referenciados en `src/WINDOWS/Tools/FFmpeg-build.json`.

## 5. Limitaciones de este inventario

- No es un SBOM completo ni sustituye una auditoría de cumplimiento.
- Las dependencias transitivas de NuGet y Cargo pueden incorporar licencias
  adicionales; deben revisarse al actualizar versiones.
- Las licencias de los paquetes se conservan en sus respectivos metadatos y
  repositorios oficiales.
- La mención de un componente no implica patrocinio, afiliación ni
  respaldo.

## 6. Cómo verificar el inventario

```powershell
# Paquetes NuGet directos y transitivos
dotnet list "src/WINDOWS/NLProjectDesktop.csproj" package --include-transitive
dotnet list "src/LINUX/NOVORA.Linux.csproj" package --include-transitive

# Árbol de dependencias Rust
cargo tree --manifest-path `
  "src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/Cargo.toml"

# Binarios incluidos
Get-ChildItem "src/WINDOWS/Tools" -Recurse -File |
  Where-Object { $_.Extension -in '.dll', '.exe' } |
  Select-Object FullName, Length
```

## 7. Contacto

Si detecta un componente omitido o una atribución incorrecta, escriba a
**aroonvaldes@gmail.com** con el asunto "Terceros NOVORA-LINK".
