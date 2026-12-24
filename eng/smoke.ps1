#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Player,

    [ValidateRange(5, 120)]
    [int]$TimeoutSeconds = 45
)

$ErrorActionPreference = 'Stop'
if (-not [Environment]::UserInteractive -or (Get-Process -Id $PID).SessionId -eq 0) {
    throw 'BLOCKED: для проверки окна Player требуется интерактивный сеанс Windows.'
}

$playerPath = (Resolve-Path -LiteralPath $Player).Path
$playerDirectory = Split-Path -Parent $playerPath
if ((Split-Path -Leaf $playerPath) -ine 'Penetration.exe' -or
    -not (Test-Path -LiteralPath (Join-Path $playerDirectory 'Penetration_Data') -PathType Container)) {
    throw 'Укажите Penetration.exe из полного каталога сборки.'
}

$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$runDirectory = (New-Item -ItemType Directory -Path (Join-Path $projectRoot "out/Smoke/$timestamp-$PID")).FullName
$playerLog = Join-Path $runDirectory 'Player.log'
$screenshot = Join-Path $runDirectory 'ProvingGround.png'
$playerArguments = @('-screen-fullscreen', '0', '-screen-width', '840', '-screen-height', '480',
    '-job-worker-count', '2', '-logFile', "`"$playerLog`"", '-penetration-smoke', "`"$screenshot`"")
Write-Host "& `"$playerPath`" $($playerArguments -join ' ')"
Write-Host "Лог Player: $playerLog"

$process = Start-Process -FilePath $playerPath -WorkingDirectory $playerDirectory -ArgumentList $playerArguments `
    -PassThru -WindowStyle Normal
try {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $sawWindow = $false
    do {
        $process.Refresh()
        $sawWindow = $sawWindow -or $process.MainWindowHandle -ne [IntPtr]::Zero
    } while (-not $process.WaitForExit(100) -and $timer.Elapsed.TotalSeconds -lt $TimeoutSeconds)

    if (-not $process.HasExited) {
        $process.Kill($true)
        throw "Player превысил таймаут $TimeoutSeconds с. Лог: $playerLog"
    }
    $playerExit = $process.ExitCode
}
finally {
    $process.Dispose()
}

Write-Host "Код выхода Player: $playerExit"
if ($playerExit -ne 0) { exit $playerExit }
if (-not $sawWindow) { throw 'BLOCKED: не удалось зарегистрировать окно Player.' }
if (-not (Test-Path -LiteralPath $screenshot -PathType Leaf) -or (Get-Item -LiteralPath $screenshot).Length -eq 0 -or
    -not (Select-String -LiteralPath $playerLog -Pattern '^R0 smoke: ProvingGround, \d+x\d+, ' -Quiet)) {
    throw "Player не подтвердил кадр сцены ProvingGround. Лог: $playerLog"
}
Write-Host "Кадр ProvingGround: $screenshot"
