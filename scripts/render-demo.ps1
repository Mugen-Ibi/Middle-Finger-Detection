#Requires -Version 7.2
# Optional release preview. Neither FFmpeg nor the raw frames are part of the application.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$demo = Join-Path $root 'artifacts/demo'
$raw = Join-Path $demo 'preview.bgra'
$before = $env:MFD_DEMO_DIR
Push-Location $root
try {
    $env:MFD_DEMO_DIR = $demo
    dotnet test -c Release --no-restore --filter 'FullyQualifiedName~BothMiddleReactionsUseTheStudioStage'
    if ($LASTEXITCODE) { throw 'Render failed.' }
    ffmpeg -v error -f rawvideo -video_size 1280x720 -framerate 30 -pixel_format bgra -i $raw -an `
        -pix_fmt yuv420p -c:v libx264 -preset slow -crf 17 -movflags +faststart -y (Join-Path $demo 'MiddleFingerDetection.mp4')
    if ($LASTEXITCODE) { throw 'Encoding failed.' }
}
finally {
    if (Test-Path -LiteralPath $raw) { Remove-Item -LiteralPath $raw }
    $env:MFD_DEMO_DIR = $before
    Pop-Location
}
