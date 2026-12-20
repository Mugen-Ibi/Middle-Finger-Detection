#Requires -Version 7.2
[CmdletBinding()]
param(
    [string] $OutputDirectory,
    [string] $VCRedistRoot
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $root 'artifacts/windows'
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $VCRedistRoot) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
    if (-not (Test-Path -LiteralPath $vswhere)) { throw 'Install the Visual C++ x64 build tools or specify -VCRedistRoot.' }
    $file = & $vswhere -products '*' -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -find 'VC\Redist\MSVC\*\x64\Microsoft.VC*.CRT\msvcp140.dll' |
        Sort-Object -Descending | Select-Object -First 1
    if (-not $file) { throw 'No Visual C++ x64 release CRT found.' }
    $VCRedistRoot = Split-Path -Parent $file
}
foreach ($name in 'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') {
    if (-not (Test-Path -LiteralPath (Join-Path $VCRedistRoot $name))) { throw "Missing CRT file: $name" }
}
$VCRedistRoot = (Resolve-Path -LiteralPath $VCRedistRoot).Path

Push-Location $root
try {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    & "$PSScriptRoot/verify-assets.ps1"
    $stage = Join-Path $root 'artifacts/publish'
    [void][IO.Directory]::CreateDirectory($stage)
    [void][IO.Directory]::CreateDirectory($OutputDirectory)
    $notice = Join-Path $OutputDirectory 'THIRD_PARTY_NOTICES.txt'
    dotnet restore src/Party.Studio --locked-mode -p:PublishProfile=Standalone
    if ($LASTEXITCODE) { throw 'Restore failed.' }
    & "$PSScriptRoot/new-notices.ps1" -Destination $notice
    dotnet publish src/Party.Studio -c Release --no-restore -p:PublishProfile=Standalone `
        "-p:VCRedistRoot=$VCRedistRoot" "-p:NoticesPath=$notice" -o $stage
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    $exe = Join-Path $OutputDirectory 'MiddleFingerDetection.exe'
    Copy-Item -LiteralPath (Join-Path $stage 'MiddleFingerDetection.exe') -Destination $exe
    $lines = foreach ($path in $exe, $notice) {
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $([IO.Path]::GetFileName($path))"
    }
    $lines | Set-Content -LiteralPath (Join-Path $OutputDirectory 'SHA256SUMS.txt') -Encoding ascii
    Get-Item -LiteralPath $exe | Format-List FullName, Length
}
finally {
    Pop-Location
}
