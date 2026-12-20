#Requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)] [string] $Destination)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$assets = Get-Content -LiteralPath (Join-Path $root 'src/Party.Studio/obj/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
$versions = @{}
foreach ($id in $assets.libraries.Keys) {
    $name, $version = $id -split '/', 2
    $versions[$name] = $version
}
foreach ($framework in $assets.project.frameworks.Values) {
    foreach ($pkg in $framework.downloadDependencies) {
        $versions[$pkg.name] = $pkg.version.TrimStart('[').Split(',')[0]
    }
}

$entries = [ordered]@{
    'Middle Finger Detection' = 'LICENSE'
    'MediaPipe Palm Detection · OpenCV Zoo (2023feb)' = 'src/Party.Vision/Models/palm_detection_mediapipe.LICENSE'
    'MediaPipe Hand Pose Estimation · OpenCV Zoo (2023feb)' = 'src/Party.Vision/Models/handpose_estimation_mediapipe.LICENSE'
    'Microsoft Fluent Emoji' = 'src/Party.Studio/Art/Fluent/LICENSE.txt'
    'Lilita One' = 'src/Party.Studio/Fonts/lilitaone/OFL.txt'
    'M PLUS Rounded 1c' = 'src/Party.Studio/Fonts/mplusrounded1c/OFL.txt'
}
$licenses = [ordered]@{
    'Microsoft.ML.OnnxRuntime' = @('LICENSE', 'ThirdPartyNotices.txt')
    'Microsoft.ML.OnnxRuntime.Managed' = @('LICENSE.txt')
    'System.Numerics.Tensors' = @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')
    'System.IO.Hashing' = @('THIRD-PARTY-NOTICES.TXT')
    'Microsoft.NETCore.App.Runtime.win-x64' = @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')
    'Microsoft.WindowsDesktop.App.Runtime.win-x64' = @('LICENSE')
}
$notes = [Text.StringBuilder]::new()
function Add-LicenseSection([string] $heading, [string] $body) {
    [void]$notes.AppendLine("===== $heading =====")
    [void]$notes.AppendLine($body.TrimEnd()).AppendLine()
}
foreach ($entry in $entries.GetEnumerator()) {
    Add-LicenseSection $entry.Key ([IO.File]::ReadAllText((Join-Path $root $entry.Value)))
}
foreach ($name in $licenses.Keys) {
    $version = $versions[$name]
    if ($name -eq 'System.IO.Hashing') {
        Add-LicenseSection "$name $version" 'Copyright Microsoft Corporation. MIT License as reproduced below for .NET.'
    }
    foreach ($file in $licenses[$name]) {
        $path = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ "$name/$version/$file" } |
            Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (-not $path) { throw "Missing $name $version $file" }
        Add-LicenseSection "$name $version / $file" ([IO.File]::ReadAllText($path))
    }
}
Add-LicenseSection 'Microsoft Windows SDK and Visual C++ runtime' @"
Microsoft.Windows.SDK.NET.Ref $($versions['Microsoft.Windows.SDK.NET.Ref'])
https://aka.ms/WinSDKLicenseURL
Microsoft Visual C++ Runtime, x64
https://learn.microsoft.com/visualstudio/releases/2026/redistribution
Copyright Microsoft Corporation. All rights reserved.
These components are subject to their respective Microsoft license terms.
For the sources of other components, see https://github.com/Mugen-Ibi/Middle-Finger-Detection/blob/main/THIRD_PARTY_NOTICES.md
"@
[IO.File]::WriteAllText($Destination, $notes.ToString().ReplaceLineEndings([Environment]::NewLine))
