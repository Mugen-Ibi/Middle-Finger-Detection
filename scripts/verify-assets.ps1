#Requires -Version 7.2
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$expected = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot 'assets.sha256')) {
    if ($line -cnotmatch '^([a-f0-9]{64})  ([\w./-]+)$') { throw "Invalid checksum entry: $line" }
    if ($expected.ContainsKey($Matches[2])) { throw "Duplicate entry: $line" }
    $expected[$Matches[2]] = $Matches[1]
}
$folders = 'src/Party.Vision/Models', 'src/Party.Studio/Art', 'src/Party.Studio/Fonts', 'tests/fixtures', 'datasets/gestures'
$fixtures = @{}
$manifest = Get-Content -LiteralPath (Join-Path $root 'datasets/gestures/manifest.json') -Raw | ConvertFrom-Json
foreach ($source in $manifest.sources) {
    if ($source.file -cnotmatch '^tests/fixtures/[a-z_]+\.jpg$' -or $fixtures.ContainsKey($source.file) -or
        -not $source.author -or -not $source.license -or $source.url -cnotmatch '^https://' -or
        $source.sha256 -cne $expected[$source.file]) { throw "Invalid fixture metadata: $($source.file)" }
    $fixtures[$source.file] = $true
}
$count = 0
foreach ($folder in $folders) {
    $items = Get-ChildItem -LiteralPath (Join-Path $root $folder) -Recurse -File
    foreach ($file in $items) {
        if ($file.Extension -notin '.ttf', '.png', '.jpg', '.onnx', '.ico', '.jsonl', '.mp4') { continue }
        $name = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        if ($file.Extension -eq '.jpg' -and -not $fixtures.ContainsKey($name)) { throw "Missing attribution: $name" }
        if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $expected[$name]) {
            throw "Missing or mismatched SHA-256: $name"
        }
        $expected.Remove($name)
        $count++
    }
}
if ($expected.Count) { throw "Missing assets: $($expected.Keys -join ', ')" }
Write-Host "Verified $count embedded and test assets."
