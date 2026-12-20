#Requires -Version 7.2
[CmdletBinding()]
param(
    [string] $Directory = (Join-Path $PSScriptRoot '../artifacts/windows'),
    [switch] $AttachDemo
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Directory = (Resolve-Path -LiteralPath $Directory).Path
$manifest = Join-Path $Directory 'SHA256SUMS.txt'
$required = @('MiddleFingerDetection.exe', 'THIRD_PARTY_NOTICES.txt')
$video = 'MiddleFingerDetection.mp4'
$items = @(Get-Content -LiteralPath $manifest)
$seen = @{}
foreach ($line in $items) {
    if ($line -cnotmatch '^([0-9a-f]{64})  ([A-Za-z0-9_.-]+)$') { throw 'Invalid checksum format.' }
    $name = $Matches[2]
    $expected = $Matches[1]
    if ($name -cnotin ($required + $video) -or $seen.ContainsKey($name)) { throw "Unexpected entry: $name" }
    $actual = (Get-FileHash -LiteralPath (Join-Path $Directory $name) -Algorithm SHA256).Hash
    if ($actual -ne $expected) { throw "Checksum failed: $name" }
    $seen[$name] = $true
    Write-Host "Verified $name  $expected"
}
foreach ($name in $required) {
    if (-not $seen.ContainsKey($name)) { throw "Missing checksum: $name" }
}
$destination = Join-Path $Directory $video
if ($AttachDemo) {
    $demo = Join-Path $PSScriptRoot "../artifacts/demo/$video"
    if ($seen.ContainsKey($video) -or (Test-Path -LiteralPath $destination)) {
        throw 'Use a fresh copy of the CI artifact when attaching the demo.'
    }
    $hash = (Get-FileHash -LiteralPath $demo -Algorithm SHA256).Hash.ToLowerInvariant()
    Copy-Item -LiteralPath $demo -Destination $destination
    if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $hash) { throw 'Demo copy failed.' }
    ($items + "$hash  $video") | Set-Content -LiteralPath $manifest -Encoding ascii
    Write-Host "Added $video  $hash"
}
elseif ((Test-Path -LiteralPath $destination) -and -not $seen.ContainsKey($video)) {
    throw 'The demo is present but its checksum is missing.'
}
