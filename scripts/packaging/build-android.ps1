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

$isCorePs = $PSVersionTable.PSVersion.Major -ge 6
$isLinuxHost = $isCorePs -and $IsLinux
$isMacOSHost = $isCorePs -and $IsMacOS

$ScriptBash = Join-Path $PSScriptRoot "build-android.sh"
if ($isLinuxHost -or $isMacOSHost) {
    & bash $ScriptBash --version $Version --output-dir $OutputDir
} else {
    $AndroidProj = Join-Path $PSScriptRoot "..\..\src\ANDROID\NLProjectAndroid.csproj"
    & dotnet build $AndroidProj -c Release -r android-arm64 -p:AndroidBuildApplicationPackage=true
}
