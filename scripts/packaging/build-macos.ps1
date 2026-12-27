<#
.SYNOPSIS
    Compila y empaqueta el cliente de macOS (.app bundle y .dmg/.zip)
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.0",
    [string]$OutputDir = "$PSScriptRoot/../../artifacts/installers",
    [string]$Arch = "osx-x64",
    [string]$BundleApk = ""
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ScriptBash = Join-Path $PSScriptRoot "build-macos.sh"
$ArgsList = @("--version", $Version, "--output-dir", $OutputDir, "--arch", $Arch)
if ($BundleApk) {
    $ArgsList += @("--bundle-apk", $BundleApk)
}

if ($IsLinux -or $IsMacOS) {
    & bash $ScriptBash @ArgsList
} else {
    Write-Host "El empaquetado de macOS debe ejecutarse en macOS/Linux o GitHub Actions." -ForegroundColor Yellow
}
