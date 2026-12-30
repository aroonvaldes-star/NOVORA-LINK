<#
.SYNOPSIS
    Script maestro para compilar y empaquetar instaladores multiplataforma (Android, Windows, Linux, macOS)
#>
[CmdletBinding()]
param(
    [ValidateSet("all", "windows", "linux", "macos", "android")]
    [string]$Platform = "all",
    [string]$Version = "1.4.0",
    [string]$AndroidVersion = "1.4.128",
    [string]$OutputDir = "$PSScriptRoot/../artifacts/installers"
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$isCorePs = $PSVersionTable.PSVersion.Major -ge 6
$isLinuxHost = $isCorePs -and $IsLinux
$isMacOSHost = $isCorePs -and $IsMacOS
$isWindowsHost = (-not $isCorePs) -or $IsWindows

$RootDir = (Resolve-Path "$PSScriptRoot/..").Path
$OutputDir = [IO.Path]::GetFullPath($OutputDir)
$PackagingDir = Join-Path $RootDir "scripts/packaging"

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

Write-Host "============================================================" -ForegroundColor Cyan
Write-Host " NOVORA-LINK: Compilación y Empaquetado Multiplataforma" -ForegroundColor Cyan
Write-Host " Versión PC: $Version | Versión Android: $AndroidVersion" -ForegroundColor Cyan
Write-Host " Plataforma: $Platform" -ForegroundColor Cyan
Write-Host " Directorio de salida: $OutputDir" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Cyan

# 1. Android
if ($Platform -in @("all", "android", "windows", "linux", "macos")) {
    Write-Host "`n>>> [1/4] Compilando APK Android (LINK Control)..." -ForegroundColor Yellow
    if ($isLinuxHost -or $isMacOSHost) {
        & bash (Join-Path $PackagingDir "build-android.sh") --version $AndroidVersion --output-dir $OutputDir
    } else {
        $AndroidScript = Join-Path $PackagingDir "build-android.ps1"
        & $AndroidScript -Version $AndroidVersion -OutputDir $OutputDir
    }
}

# 2. Windows
if ($Platform -in @("all", "windows")) {
    Write-Host "`n>>> [2/4] Compilando e instalador de Windows (Inno Setup)..." -ForegroundColor Yellow
    if ($isWindowsHost -or ($null -ne (Get-Command "ISCC.exe" -ErrorAction SilentlyContinue))) {
        $WinScript = Join-Path $PackagingDir "build-windows.ps1"
        & $WinScript -Version $Version -OutputDir $OutputDir
    } else {
        Write-Host "El instalador Inno Setup .exe se genera en Windows o en el flujo GitHub Actions CI." -ForegroundColor DarkYellow
    }
}

# 3. Linux
if ($Platform -in @("all", "linux")) {
    Write-Host "`n>>> [3/4] Compilando paquetes Linux (.deb, .tar.gz, installer.sh)..." -ForegroundColor Yellow
    if ($isLinuxHost -or $isMacOSHost) {
        & bash (Join-Path $PackagingDir "build-linux.sh") --version $Version --output-dir $OutputDir
    } else {
        Write-Host "Los paquetes Linux se generan nativamente en Linux o en GitHub Actions CI." -ForegroundColor DarkYellow
    }
}

# 4. macOS
if ($Platform -in @("all", "macos")) {
    Write-Host "`n>>> [4/4] Compilando paquetes macOS (.app bundle, .zip)..." -ForegroundColor Yellow
    if ($isLinuxHost -or $isMacOSHost) {
        & bash (Join-Path $PackagingDir "build-macos.sh") --version $Version --output-dir $OutputDir
    } else {
        Write-Host "El paquete macOS se genera en macOS/Linux o en GitHub Actions CI." -ForegroundColor DarkYellow
    }
}

# Consolidar SHA-256
$HashFile = Join-Path $OutputDir "SHA256SUMS.txt"
$AllFiles = Get-ChildItem -Path $OutputDir -File | Where-Object { $_.Extension -in @(".apk", ".gz", ".deb", ".sh", ".dmg", ".zip", ".exe") }
$Hashes = foreach ($file in $AllFiles) {
    $h = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$h  $($file.Name)"
}
$Hashes | Set-Content -LiteralPath $HashFile -Encoding ascii

Write-Host "============================================================" -ForegroundColor Green
Write-Host " [RESUMEN FINAL] Instaladores generados exitosamente en: $OutputDir" -ForegroundColor Green
$Hashes | ForEach-Object { Write-Host "  $_" -ForegroundColor Green }
Write-Host "============================================================" -ForegroundColor Green
