#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Player, [switch]$R2)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$series = if ($R2) { 'R2Player' } else { 'R1Player' }
$out = New-Item -ItemType Directory -Path (Join-Path $root "out/$series/$(Get-Date -Format yyyyMMdd-HHmmss-fff)-$PID")
$log = Join-Path $out.FullName 'Player.log'
. (Join-Path $PSScriptRoot "native-player.ps1")

$arguments = @(
    '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
    '-logFile', ('"{0}"' -f $log), '-penetration-vehicle-smoke', ('"{0}"' -f $out.FullName)
)
if ($R2) {
    $arguments[3] = '2560'
    $arguments[5] = '1440'
    $arguments += '-penetration-r2-smoke'
}
$process = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Normal -PassThru
$held = [System.Collections.Generic.HashSet[byte]]::new()
$window = [IntPtr]::Zero
try {
    Write-Host "$series и свидетельства: $($out.FullName)"
    Wait-File (Join-Path $out.FullName 'native-ready') 50
    $process.Refresh()
    $window = $process.MainWindowHandle
    if ($window -eq [IntPtr]::Zero) { throw "У Player отсутствует окно. $log" }
    [uint32]$owner = 0
    [void][R1Window]::GetWindowThreadProcessId($window, [ref]$owner)
    if ($owner -ne $process.Id) { throw "Окно не принадлежит запущенному Player. $log" }
    Set-PlayerForeground
    Write-Host 'Окно Player получило фокус. Проверка движения и камеры.'
    Capture-Cursor
    Start-Sleep -Milliseconds 150
    Send-Key 0x57 $true
    Start-Sleep -Milliseconds 2400
    Send-Key 0x44 $true
    Start-Sleep -Milliseconds 650
    Send-Key 0x44 $false
    Send-Key 0x57 $false
    Send-Mouse 1 64 -18
    Start-Sleep -Milliseconds 150
    Send-Mouse 0x800 0 0 120
    Send-Tap 0x72
    Start-Sleep -Milliseconds 410
    Verify-FocusSwitch
    Write-Host 'Фокус Player восстановлен. Проверка сброса.'
    Capture-Cursor
    Start-Sleep -Milliseconds 270
    Send-Tap 0x52
    Start-Sleep -Milliseconds 460
    if ($R2) {
        foreach ($chord in @(@(0x57, 0x41), @(0x57, 0x44), @(0x53, 0x41), @(0x53, 0x44))) {
            Send-Key $chord[0] $true
            Send-Key $chord[1] $true
            Start-Sleep -Milliseconds 960
            Send-Key $chord[1] $false
            Send-Key $chord[0] $false
            Send-Tap 0x52
            Start-Sleep -Milliseconds 360
        }
        Send-Mouse 1 345 -220
        Start-Sleep -Milliseconds 1150
        Send-Mouse 1 -245 262
        Start-Sleep -Milliseconds 790
        Send-Tap 0x43
        Send-Tap 0x43
        Send-Tap 0x43
        Send-Tap 0x1B
        Start-Sleep -Milliseconds 420
        Set-Content -LiteralPath (Join-Path $out.FullName 'native-pause') -Value 'Opened pause menu'
        Start-Sleep -Milliseconds 720
        Send-Tap 0x1B
        Send-Tap 0x52
        Start-Sleep -Milliseconds 480
    }
    Set-Content -LiteralPath (Join-Path $out.FullName 'native-done') -Value 'Native Windows input complete'
    if (-not $process.WaitForExit(180000)) { throw "Таймаут физического прогона. $log" }
    $measurements = Join-Path $out.FullName 'measurements.txt'
    if (Test-Path -LiteralPath $measurements) { Get-Content -LiteralPath $measurements }
    if ($process.ExitCode -ne 0) { throw "R1 Player завершился с кодом $($process.ExitCode). $log" }
    if (@(Get-ChildItem -LiteralPath $out.FullName -Filter '*.png' -File).Count -lt 10) {
        throw "R1 Player не сохранил все скриншоты. $log"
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
