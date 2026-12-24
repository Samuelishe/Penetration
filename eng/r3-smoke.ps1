#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Player, [switch]$CombatOnly)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$out = New-Item -ItemType Directory -Path (Join-Path $root "out/R3Player/$(Get-Date -Format yyyyMMdd-HHmmss-fff)-$PID")
$log = Join-Path $out.FullName 'Player.log'
. (Join-Path $PSScriptRoot 'native-player.ps1')

function Wait-Phase([string]$name) {
    Wait-File (Join-Path $out.FullName $name) 55
}
function Signal([string]$name) {
    Set-Content -LiteralPath (Join-Path $out.FullName $name) -Value 'Native Windows input complete'
}
function Resume-GameplayInput {
    Set-PlayerForeground
    if ([R1Window]::IsCursorShowing()) {
        Capture-Cursor
        Start-Sleep -Milliseconds 160
    }
}
function Wheel([int]$direction, [int]$count) {
    for ($index = 0; $index -lt $count; $index++) {
        Send-Mouse 0x800 0 0 ($direction * 120)
        Start-Sleep -Milliseconds 100
    }
}

$arguments = @('-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080',
    '-logFile', ('"{0}"' -f $log), '-penetration-combat-smoke', ('"{0}"' -f $out.FullName))
if ($CombatOnly) { $arguments += '-penetration-combat-only' }
$process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $arguments -WindowStyle Normal -PassThru
$held = [System.Collections.Generic.HashSet[byte]]::new()
$window = [IntPtr]::Zero
try {
    Write-Host "R3 Player: $($out.FullName)"
    Wait-Phase native-start
    $process.Refresh()
    $window = $process.MainWindowHandle
    if ($window -eq 0) { throw "Player window not found. $log" }
    Resume-GameplayInput
    Signal start-done
    if (-not $CombatOnly) {
        Wait-Phase native-nav
        Resume-GameplayInput
        Send-Key 0x57 $true
        Start-Sleep -Milliseconds 1550
        Send-Mouse 1 268 30
        Start-Sleep -Milliseconds 750
        Send-Key 0x57 $false
        Wheel 1 8
        Send-Key 0x57 $true
        Start-Sleep -Milliseconds 850
        Send-Key 0x57 $false
        Wheel -1 6
        Start-Sleep -Milliseconds 400
        Signal nav-done

    }

    Wait-Phase native-fire
    Resume-GameplayInput
    if (Select-String -LiteralPath (Join-Path $out.FullName 'measurements.txt') -Pattern '^FAIL NAV' -Quiet) {
        throw "Unexpected navigation or input before firing. $log"
    }
    Send-Tap 0x52
    Start-Sleep -Milliseconds 750
    Send-Mouse 1 3 5
    Signal third-aim
    Wait-Phase third-trigger
    Resume-GameplayInput
    Capture-Cursor
    Start-Sleep -Milliseconds 190
    Capture-Cursor
    Wait-Phase native-optics
    Resume-GameplayInput
    Wheel 1 6
    for ($step = 1; $step -le 3; $step++) {
        Wait-Phase "scope-$step-aim"
        Resume-GameplayInput
        $aimY = if ($step -eq 1) { -8 } else { 0 }
        Send-Mouse 1 -2 $aimY
        Signal "scope-$step-adjusted"
        Wait-Phase "scope-$step-trigger"
        Resume-GameplayInput
        Capture-Cursor
        Wait-Phase "scope-$step-done"
        if ($step -lt 3) { Wheel 1 1 }
    }
    $volleyDone = Join-Path $out.FullName 'volley-done'
    for ($extra = 1; $extra -le 16; $extra++) {
        $extraTrigger = Join-Path $out.FullName "extra-$extra-trigger"
        $deadline = (Get-Date).AddSeconds(16)
        while (-not ((Test-Path $extraTrigger) -or (Test-Path $volleyDone))) {
            if ($process.HasExited -or (Get-Date) -gt $deadline) { throw "Player did not finish the optical volley. $log" }
            Start-Sleep -Milliseconds 50
        }
        if (Test-Path $volleyDone) { break }
        Resume-GameplayInput
        Capture-Cursor
    }
    Wait-Phase volley-done
    Wheel -1 5
    Start-Sleep -Milliseconds 600
    Signal fire-done

    Wait-Phase native-ammo
    Resume-GameplayInput
    Send-Tap 0x32
    Signal ammo-two
    Wait-Phase check-slot-three
    Resume-GameplayInput
    Send-Tap 0x33
    Signal ammo-three

    if (-not $CombatOnly) {
        Wait-Phase native-training
        Resume-GameplayInput
        Send-Tap 0x52
        Start-Sleep -Milliseconds 750
        Send-Tap 0x54
        Wait-Phase native-repair
        Resume-GameplayInput
        Send-Tap 0x34
        Wait-Phase native-pause
        Resume-GameplayInput
        Send-Tap 0x1B
        Wait-Phase native-pause-click
        $screen = [System.Windows.Forms.Screen]::FromHandle($window).Bounds
        [System.Windows.Forms.Cursor]::Position = [System.Drawing.Point]::new($screen.X + 60, $screen.Y + 70)
        Capture-Cursor
        Signal pause-click-done
        Wait-Phase native-resume
        Send-Tap 0x1B
        Verify-FocusSwitch
        Capture-Cursor
        Start-Sleep -Milliseconds 370
        Signal resume-done

        Wait-Phase benchmark-reset
        Resume-GameplayInput
        Send-Tap 0x52
        Start-Sleep -Milliseconds 560
        Signal benchmark-ready
        Wait-Phase benchmark-fire
        Resume-GameplayInput
        for ($shot = 0; $shot -lt 4; $shot++) {
            Capture-Cursor
            Start-Sleep -Milliseconds 2050
        }
        Signal benchmark-done

    }

    if (-not $process.WaitForExit(55000)) { throw "Timed out waiting for R3 Player. $log" }
    Get-Content -LiteralPath (Join-Path $out.FullName 'measurements.txt')
    if ($process.ExitCode -ne 0) { throw "R3 Player exit $($process.ExitCode). $log" }
    $minimumCaptures = if ($CombatOnly) { 7 } else { 31 }
    if (@(Get-ChildItem -LiteralPath $out.FullName -Filter '*.png' -File).Count -lt $minimumCaptures) {
        throw "R3 screenshots are incomplete. $log"
    }
}
finally {
    foreach ($key in $held) { [void][R1Window]::Key($key, $false) }
    if (-not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(3000)) { $process.Kill() }
    }
    $process.Dispose()
}
