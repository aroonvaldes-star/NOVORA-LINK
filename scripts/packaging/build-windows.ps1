<#
.SYNOPSIS
    Compila y empaqueta el cliente de Windows y genera el instalador unificado (.exe)
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.0",
    [string]$OutputDir = "$PSScriptRoot\..\..\artifacts\installers",
    [string]$BundleApk = "$PSScriptRoot\..\..\artifacts\android-release\LinkControl.apk",
    [switch]$AllowPrebuiltRelay
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RootDir = (Resolve-Path "$PSScriptRoot\..\..").Path
$PublishDir = Join-Path $RootDir "artifacts\publish\win-x64"
$ComplianceDir = Join-Path $RootDir "artifacts\compliance"
$OutputDir = [IO.Path]::GetFullPath($OutputDir)

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " NOVORA-LINK: Empaquetador Windows (win-x64)" -ForegroundColor Cyan
Write-Host " Versión: $Version" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

# 0. Compilar relay nativo Rust (obligatorio salvo -AllowPrebuiltRelay)
$RelayExeDst = Join-Path $RootDir "src\WINDOWS\Tools\LinkEngine\LENetworkRelay.exe"
$CargoCmd = Get-Command cargo -ErrorAction SilentlyContinue
if ($CargoCmd) {
    Write-Host "[0/4] Compilando relay nativo Rust (NovoraRelay)..." -ForegroundColor Yellow
    $RelayManifest = Join-Path $RootDir "src\WINDOWS\LinkEngine\Network\Native\NovoraRelay\Cargo.toml"
    $RelayExeSrc = Join-Path $RootDir "src\WINDOWS\LinkEngine\Network\Native\NovoraRelay\target\release\novora-linkengine-relay.exe"
    & cargo build --release --locked --manifest-path $RelayManifest
    if ($LASTEXITCODE -ne 0) { throw "Fallo al compilar NovoraRelay." }
    if (-not (Test-Path $RelayExeSrc)) { throw "No se encontró el binario compilado: $RelayExeSrc" }
    Copy-Item -Path $RelayExeSrc -Destination $RelayExeDst -Force
} elseif ($AllowPrebuiltRelay) {
    if (-not (Test-Path -LiteralPath $RelayExeDst -PathType Leaf)) {
        throw "Se pasó -AllowPrebuiltRelay pero no existe un LENetworkRelay.exe precompilado en: $RelayExeDst"
    }
    Write-Warning "No se encontró 'cargo' en PATH; se reutilizará LENetworkRelay.exe precompilado ($RelayExeDst) por -AllowPrebuiltRelay. Verifica que no esté desactualizado."
} else {
    throw "No se encontró 'cargo' en PATH para compilar NovoraRelay (LENetworkRelay.exe). Instala Rust/Cargo o pasa -AllowPrebuiltRelay para reutilizar explícitamente un binario precompilado."
}

# 1. Publicar Windows self-contained
Write-Host "[1/4] Publicando binarios de Windows (.NET 8 self-contained win-x64)..." -ForegroundColor Yellow
$DesktopProj = Join-Path $RootDir "src\WINDOWS\NLProjectDesktop.csproj"
& dotnet publish $DesktopProj -c Release -r win-x64 --self-contained true -p:Version=$Version -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "Fallo al publicar el proyecto de Windows." }

# 2. Integrar compañero Android (LinkControl.apk)
Write-Host "[2/4] Integrando compañero móvil Android (LinkControl.apk)..." -ForegroundColor Yellow
$AndroidDest = Join-Path $PublishDir "Android"
if (-not (Test-Path $AndroidDest)) { New-Item -ItemType Directory -Path $AndroidDest -Force | Out-Null }

if (Test-Path $BundleApk) {
    Copy-Item -Path $BundleApk -Destination (Join-Path $AndroidDest "LinkControl.apk") -Force
    $DescriptorSrc = Join-Path (Split-Path $BundleApk -Parent) "NLAndroidRelease.json"
    if (Test-Path $DescriptorSrc) {
        Copy-Item -Path $DescriptorSrc -Destination (Join-Path $AndroidDest "NLAndroidRelease.json") -Force
    }
} else {
    Write-Warning "No se encontró LinkControl.apk en $BundleApk. Asegúrate de compilar Android antes."
}

# 3. Preparar Compliance y dependencias legales
Write-Host "[3/4] Preparando compliance y fuentes de terceros..." -ForegroundColor Yellow
$PrepareScript = Join-Path $RootDir "scripts\Prepare-ThirdPartyCompliance.ps1"
if (Test-Path $PrepareScript) {
    & $PrepareScript -PublishDir $PublishDir -OutputDir $ComplianceDir
}

# 4. Compilar instalador Inno Setup
Write-Host "[4/4] Compilando instalador Inno Setup unificado..." -ForegroundColor Yellow
$UnifiedScript = Join-Path $RootDir "scripts\Build-UnifiedInstaller.ps1"
$SetupBaseName = "NOVORA-Setup-$Version-win-x64"
& $UnifiedScript -PublishDir $PublishDir -ComplianceDir $ComplianceDir -Version $Version -OutputBaseFilename $SetupBaseName

# Copiar a artifacts/installers
$InstallerOut = Join-Path $RootDir "Installer\output\$SetupBaseName.exe"
if (Test-Path $InstallerOut) {
    Copy-Item $InstallerOut -Destination (Join-Path $OutputDir "$SetupBaseName.exe") -Force
    if (Test-Path "$InstallerOut.sha256") {
        Copy-Item "$InstallerOut.sha256" -Destination (Join-Path $OutputDir "$SetupBaseName.exe.sha256") -Force
    }
    Write-Host "============================================================" -ForegroundColor Green
    Write-Host " [ÉXITO] Instalador de Windows generado:" -ForegroundColor Green
    Write-Host " -> $(Join-Path $OutputDir "$SetupBaseName.exe")" -ForegroundColor Green
    Write-Host "============================================================" -ForegroundColor Green
}
