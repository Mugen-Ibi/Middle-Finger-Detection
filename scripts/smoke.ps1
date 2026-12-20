#Requires -Version 7.2
[CmdletBinding()]
param(
    [string] $Exe = (Join-Path $PSScriptRoot '../artifacts/windows/MiddleFingerDetection.exe'),
    [string] $CameraName,
    [switch] $Clip
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$uia = [Windows.Automation.AutomationElement]
$child = [Windows.Automation.TreeScope]::Children
$descendants = [Windows.Automation.TreeScope]::Descendants

function Wait-ForStudio([string] $Description, [scriptblock] $Query, [int] $Seconds = 10) {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($watch.Elapsed.TotalSeconds -lt $Seconds) {
        if ($app.HasExited) { throw "Exited while waiting for $Description. Exit code $($app.ExitCode)." }
        try {
            $result = & $Query
            if ($result) { return $result }
        }
        catch [Windows.Automation.ElementNotAvailableException] {
            # WPF may replace an automation peer when a window changes state.
        }
        Start-Sleep -Milliseconds 80
    }
    throw "Timed out waiting for $Description."
}

function Get-StudioWindow([string] $Title) {
    $byTitle = [Windows.Automation.PropertyCondition]::new($uia::NameProperty, $Title)
    $windowType = [Windows.Automation.PropertyCondition]::new($uia::ControlTypeProperty, [Windows.Automation.ControlType]::Window)
    $matchWindow = [Windows.Automation.AndCondition]::new($byTitle, $windowType)
    Wait-ForStudio $Title {
        foreach ($top in $uia::RootElement.FindAll($child, $byProcess)) {
            if ($top.Current.Name -eq $Title) { return $top }
            $owned = $top.FindFirst($descendants, $matchWindow)
            if ($owned) { return $owned }
        }
    } 25
}

function Get-StudioControl($Window, [string] $Id) {
    $byId = [Windows.Automation.PropertyCondition]::new($uia::AutomationIdProperty, $Id)
    Wait-ForStudio $Id { $Window.FindFirst($descendants, $byId) }
}

function Invoke-StudioControl($Window, [string] $Id) {
    $element = Get-StudioControl $Window $Id
    [void](Wait-ForStudio "enabled $Id" { $element.Current.IsEnabled })
    $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Select-StudioOption($Window, [string] $Id) {
    $element = Get-StudioControl $Window $Id
    $pattern = $element.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select()
    [void](Wait-ForStudio "selection $Id" { $pattern.Current.IsSelected })
}

function Close-StudioWindow($Window) {
    $Window.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
}

function Test-StudioNetwork {
    $connections = Get-NetTCPConnection -ErrorAction Stop | Where-Object { $_.OwningProcess -eq $app.Id }
    if ($connections) { throw 'Unexpected TCP sockets on the studio process.' }
    $children = Get-CimInstance -ClassName Win32_Process -Filter "ParentProcessId=$($app.Id)"
    if ($children) { throw "Unexpected child process: $($children.Name)" }
    Write-Host 'No open TCP sockets or child processes at inspection.'
}

function Test-StudioRuntime {
    $app.Refresh()
    $ort = $app.Modules | Where-Object { $_.ModuleName -eq 'onnxruntime.dll' }
    if (-not $ort -or -not $ort.FileName.StartsWith($run, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Did not load the bundled ONNX runtime.'
    }
    $app.Modules | Where-Object { $_.ModuleName -match '^(vcruntime140|msvcp140|onnxruntime)' } |
        ForEach-Object { Write-Host "$($_.ModuleName) bundled=$($_.FileName.StartsWith($run, [StringComparison]::OrdinalIgnoreCase))" }
}

function Test-StudioCamera {
    $devices = Get-StudioControl $main 'Devices'
    [void](Wait-ForStudio 'device enumeration' { $devices.Current.IsEnabled })
    $expand = $devices.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    $match = [Windows.Automation.PropertyCondition]::new($uia::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem)
    $byName = [Windows.Automation.PropertyCondition]::new($uia::NameProperty, $CameraName)
    $device = Wait-ForStudio 'requested camera by exact name' {
        foreach ($item in $devices.FindAll($descendants, $match)) {
            if ($item.Current.Name -ceq $CameraName -or $item.FindFirst($descendants, $byName)) {
                return $item
            }
        }
    }
    $device.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $expand.Collapse()
    Invoke-StudioControl $main 'Camera'
    [void](Wait-ForStudio 'camera start or diagnostic' {
        $status.Current.Name -eq 'カメラ使用中' -or
            ($status.Current.Name -eq 'カメラ オフ' -and $message.Current.Name -match '映像|アクセス|開始できません')
    } 40)
    if ($status.Current.Name -ne 'カメラ使用中') {
        $reason = $message.Current.Name
        [void](Wait-ForStudio 'camera retry after failure' { (Get-StudioControl $main 'Camera').Current.IsEnabled })
        [void](Wait-ForStudio 'photo available after failure' { (Get-StudioControl $main 'Photo').Current.IsEnabled })
        Select-StudioOption $main 'PadMiddle'
        Invoke-StudioControl $main 'Rehearse'
        Invoke-StudioControl $main 'Exit'
        if (-not $app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'Failed to exit after camera error.' }
        throw "No video from the selected camera. Retry, photo, rehearsal and exit recovered. $reason"
    }
    $performance = Get-StudioControl $main 'Performance'
    [void](Wait-ForStudio 'inference timing' { $performance.Current.Name -like '*推論*' })
    Write-Host "Capture $($performance.Current.Name)"
    Test-StudioNetwork
    $pause = (Get-StudioControl $main 'Pause').GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    $pause.Toggle()
    $feed = Get-StudioControl $main 'FeedLabel'
    [void](Wait-ForStudio 'paused' { $feed.Current.Name -eq '認識を一時停止中' })
    $pause.Toggle()
    [void](Wait-ForStudio 'resumed' { $feed.Current.Name -eq 'カメラ' })
    Invoke-StudioControl $main 'Focus'
    Invoke-StudioControl $main 'FocusStop'
    Invoke-StudioControl $main 'Focus'
    [void](Wait-ForStudio 'camera release' { (Get-StudioControl $main 'Status').Current.Name -eq 'カメラ オフ' })
    Write-Host 'Camera start, inference, pause, resume, enlarged view and stop passed.'
}

# Isolate extraction in a unique, initially empty directory. Copy only the exe.
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../artifacts/smoke'))
$token = '実行 確認-' + [guid]::NewGuid().ToString('N')
$run = Join-Path $root $token
$binary = Join-Path $run 'MiddleFingerDetection.exe'
$bundle = Join-Path $run 'runtime'
$oldBase = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
$app = $null
try {
    [void][IO.Directory]::CreateDirectory($run)
    Copy-Item -LiteralPath $Exe -Destination $binary
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $bundle
    $app = Start-Process -FilePath $binary -ArgumentList '--self-test' -WorkingDirectory $run -WindowStyle Hidden -PassThru
    if (-not $app.WaitForExit(45000) -or $app.ExitCode -ne 0) { throw 'Packaged model self-test failed.' }
    $app.Dispose()
    $app = $null
    $native = Get-ChildItem -LiteralPath $bundle -Recurse -File | Select-Object -ExpandProperty Name
    foreach ($name in 'onnxruntime.dll', 'msvcp140.dll', 'msvcp140_1.dll', 'vcruntime140.dll', 'vcruntime140_1.dll') {
        if ($name -notin $native) { throw "Missing bundled file: $name" }
    }
    Write-Host 'Isolated single-file runtime, native dependencies and both models passed.'

    $photo = (Resolve-Path (Join-Path $PSScriptRoot '../tests/fixtures/middle_palm.jpg')).Path
    $app = Start-Process -FilePath $binary -ArgumentList ('"' + $photo + '"') -WorkingDirectory $run -WindowStyle Hidden -PassThru
    $byProcess = [Windows.Automation.PropertyCondition]::new($uia::ProcessIdProperty, [int]$app.Id)
    $main = Get-StudioWindow 'Middle Finger Detection'
    $status = Get-StudioControl $main 'Status'
    if ($status.Current.Name -ne 'カメラ オフ') { throw 'Camera was not off at launch.' }
    $message = Get-StudioControl $main 'StatusDetail'
    [void](Wait-ForStudio 'embedded models classifying a middle finger' { $message.Current.Name -like '写真で「中指」*' })
    Invoke-StudioControl $main 'Export'
    $photoDialog = Get-StudioWindow '演出の保存'
    $hands = Get-StudioControl $photoDialog 'IncludeHand'
    if (-not $hands.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected) {
        throw 'Image export must default to a transparent sticker.'
    }
    Select-StudioOption $photoDialog 'OverlayOnly'
    Invoke-StudioControl $photoDialog 'AdjustTips'
    $alignment = Get-StudioWindow '指先を調整'
    Select-StudioOption $alignment 'Anchor2'
    Invoke-StudioControl $alignment 'ApplyAnchors'
    Select-StudioOption $photoDialog 'Composite'
    $position = (Get-StudioControl $photoDialog 'Position').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
    $position.SetValue(480)
    [void](Wait-ForStudio 'photo timeline' { $position.Current.Value -eq 480 })
    Select-StudioOption $photoDialog 'Apng'
    Invoke-StudioControl $photoDialog 'DismissExport'
    Invoke-StudioControl $main 'PhotoClose'
    Write-Host 'EXIF-rotated middle finger, fingertip adjustment, transparent overlay, opt-in photo and frame selection passed.'
    Test-StudioRuntime
    foreach ($pose in 'Like', 'Peace', 'Rock', 'Dislike', 'Middle', 'DoubleMiddle') {
        Select-StudioOption $main "Pad$pose"
    }
    [void](Get-StudioControl $main 'Finger')
    Invoke-StudioControl $main 'Export'
    $export = Get-StudioWindow '透過スタンプの保存'
    Select-StudioOption $export 'Apng'
    Select-StudioOption $export 'Png'
    Invoke-StudioControl $export 'DismissExport'
    Invoke-StudioControl $main 'Settings'
    $settings = Get-StudioWindow '設定'
    [void](Get-StudioControl $settings 'Hold')
    Close-StudioWindow $settings
    Invoke-StudioControl $main 'Help'
    $help = Get-StudioWindow '使い方'
    Invoke-StudioControl $help 'Licenses'
    Close-StudioWindow (Get-StudioWindow 'Middle Finger Detection · ライセンス')
    Invoke-StudioControl $help 'Submit'
    Invoke-StudioControl $main 'Output'
    $dialog = Get-StudioWindow '出力ウィンドウ'
    Invoke-StudioControl $dialog 'Submit'
    $output = Get-StudioWindow 'Middle Finger Detection - Output'
    Invoke-StudioControl $main 'Rehearse'
    Test-StudioNetwork
    Close-StudioWindow $output
    [void](Wait-ForStudio 'output closed' { (Get-StudioControl $main 'Output').Current.Name -eq '出力ウィンドウ' })
    $app.Refresh()
    Write-Host "Six pads, sticker formats, settings, embedded notices, output and rehearsal passed. Private memory $([math]::Round($app.PrivateMemorySize64 / 1MB)) MiB."
    if ($CameraName) { Test-StudioCamera }
    Invoke-StudioControl $main 'Exit'
    if (-not $app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'Studio did not exit normally.' }
    Write-Host 'Clean exit.'
    if ($Clip) {
        $app.Dispose()
        $app = $null
        $inputFile = (Resolve-Path (Join-Path $PSScriptRoot '../artifacts/screens/手の動画 入力.mp4')).Path
        $app = Start-Process -FilePath $binary -ArgumentList ('"' + $inputFile + '"') -WorkingDirectory $run -WindowStyle Hidden -PassThru
        $byProcess = [Windows.Automation.PropertyCondition]::new($uia::ProcessIdProperty, [int]$app.Id)
        $movie = Get-StudioWindow '動画に演出をつける'
        $summary = Get-StudioControl $movie 'ClipStatus'
        Invoke-StudioControl $movie 'Analyze'
        [void](Wait-ForStudio 'two reactions in MP4' { $summary.Current.Name -like '演出を 2 回*' } 70)
        $playhead = (Get-StudioControl $movie 'ClipPosition').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
        $badge = Get-StudioControl $movie 'ClipBadge'
        $playhead.SetValue(18)
        [void](Wait-ForStudio 'single in movie' { $badge.Current.Name -eq '中指' })
        $playhead.SetValue(44)
        [void](Wait-ForStudio 'double in movie' { $badge.Current.Name -eq '両手の中指' })
        Test-StudioNetwork
        Invoke-StudioControl $movie 'DismissClip'
        $main = Get-StudioWindow 'Middle Finger Detection'
        Invoke-StudioControl $main 'Exit'
        if (-not $app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'Studio did not exit after clip.' }
        Write-Host 'Clip file launch, middle, double, seeking and exit passed.'
    }
}
finally {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $oldBase
    if ($app) {
        if (-not $app.HasExited) {
            $app.Kill()
            $app.WaitForExit()
        }
        $app.Dispose()
    }
    if (Test-Path -LiteralPath $run) {
        $resolved = (Resolve-Path -LiteralPath $run).Path
        if ([IO.Path]::GetDirectoryName($resolved) -ne $root -or [IO.Path]::GetFileName($resolved) -ne $token) {
            throw 'Unexpected smoke-test directory.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
