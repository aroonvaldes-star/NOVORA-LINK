[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [ValidateSet('Auto', 'Windows', 'Linux', 'Apple', 'All')][string]$Platform = 'Auto',
    [switch]$SkipNative
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

if ($Platform -eq 'Auto') {
    if ($IsLinux) { $Platform = 'Linux' }
    elseif ($IsMacOS) { $Platform = 'Apple' }
    else { $Platform = 'Windows' }
}

$roots = switch ($Platform) {
    'Windows' { @(Join-Path $repo 'tests/WINDOWS') }
    'Linux'   { @(Join-Path $repo 'tests/LINUX') }
    'Apple'   { @(Join-Path $repo 'tests/APPLE') }
    'All'     { @(Join-Path $repo 'tests/WINDOWS'), (Join-Path $repo 'tests/LINUX'), (Join-Path $repo 'tests/APPLE') }
}

$projects = @($roots | Where-Object { Test-Path $_ } | ForEach-Object {
    Get-ChildItem $_ -Recurse -Filter '*.csproj' |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
} | Sort-Object FullName)

if (-not $projects.Count) { throw "No se encontraron suites de pruebas para la plataforma '$Platform'." }

$extraArgs = @()
if ($SkipNative) { $extraArgs += '--skip-native' }

$failed = @()
foreach ($project in $projects) {
    Write-Host "Pruebas [$Platform]: $($project.Directory.Name)"
    if ($extraArgs.Count -gt 0) {
        & dotnet run --project $project.FullName -c $Configuration --verbosity quiet -- @extraArgs
    } else {
        & dotnet run --project $project.FullName -c $Configuration --verbosity quiet
    }
    if ($LASTEXITCODE -ne 0) { $failed += $project.Directory.Name }
}
if ($failed.Count) { throw "Fallaron $($failed.Count) suites: $($failed -join ', ')" }
Write-Host "$($projects.Count) suites correctas para plataforma '$Platform'."
