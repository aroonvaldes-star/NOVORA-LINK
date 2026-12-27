<#
.SYNOPSIS
    Compila y empaqueta el APK de Android (LINK Control)
#>
[CmdletBinding()]
param(
    [string]$Version = "1.4.128",
    [string]$OutputDir = "$PSScriptRoot/../../artifacts/installers"
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ScriptBash = Join-Path $PSScriptRoot "build-android.sh"
if ($IsLinux -or $IsMacOS) {
    & bash $ScriptBash --version $Version --output-dir $OutputDir
} else {
    $AndroidProj = Join-Path $PSScriptRoot "..\..\src\ANDROID\NLProjectAndroid.csproj"
    & dotnet build $AndroidProj -c Release -r android-arm64
}
