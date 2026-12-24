#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Player
)

$ErrorActionPreference = 'Stop'
$executable = (Resolve-Path -LiteralPath $Player).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$output = New-Item -ItemType Directory -Path (Join-Path $root ('out/R4Player/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + "-$PID"))
$log = Join-Path $output.FullName 'Player.log'
$arguments = @(
    '-screen-fullscreen', '0', '-screen-width', '1280', '-screen-height', '720',
    '-penetration-duel-smoke', ('"' + $output.FullName + '"'), '-logFile', ('"' + $log + '"')
)
Write-Host "R4 Player: $($output.FullName)"
$process = Start-Process -FilePath $executable -ArgumentList $arguments -PassThru
try {
    if (-not $process.WaitForExit(85000)) {
        $process.Kill()
        throw "Превышено время ожидания R4 Player. Журнал: $log"
    }
    $code = $process.ExitCode
}
finally {
    $process.Dispose()
}
$summary = Join-Path $output.FullName 'duel.txt'
if (Test-Path -LiteralPath $summary) { Get-Content -LiteralPath $summary }
if ($code -ne 0 -or -not (Test-Path -LiteralPath $summary) -or
    -not (Select-String -LiteralPath $summary -Pattern 'RESULT PASS$' -Quiet)) {
    throw "Проверка R4 Player завершилась с кодом $code. Журнал: $log"
}
