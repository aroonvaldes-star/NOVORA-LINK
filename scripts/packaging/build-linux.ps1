<#
.SYNOPSIS
    Compila y empaqueta el cliente de Linux (tarball, instalador universal .sh y .deb)
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.0",
    [string]$OutputDir = "$PSScriptRoot/../../artifacts/installers",
    [string]$BundleApk = ""
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ScriptBash = Join-Path $PSScriptRoot "build-linux.sh"
$ArgsList = @("--version", $Version, "--output-dir", $OutputDir)
if ($BundleApk) {
    $ArgsList += @("--bundle-apk", $BundleApk)
}

if ($IsLinux -or $IsMacOS) {
    & bash $ScriptBash @ArgsList
} else {
    Write-Host "La generación nativa de paquetes Linux debe ejecutarse en Linux o mediante WSL/Docker/CI." -ForegroundColor Yellow
}
