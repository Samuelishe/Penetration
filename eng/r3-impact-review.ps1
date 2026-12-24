#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Player)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$out = New-Item -ItemType Directory -Path (Join-Path $root "out/R3Impacts/$(Get-Date -Format yyyyMMdd-HHmmss-fff)-$PID")
$log = Join-Path $out.FullName 'Player.log'
$arguments = @('-screen-fullscreen', '0', '-screen-width', '1920', '-screen-height', '1080',
    '-logFile', ('"{0}"' -f $log), '-penetration-impact-review', ('"{0}"' -f $out.FullName))
$process = Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe) -ArgumentList $arguments -WindowStyle Normal -PassThru
try {
    Write-Host "R3 impact review: $($out.FullName)"
    if (-not $process.WaitForExit(55000)) { throw "Timed out waiting for impact captures. $log" }
    Get-Content -LiteralPath (Join-Path $out.FullName 'impacts.txt')
    if ($process.ExitCode -ne 0) { throw "R3 impact review exit $($process.ExitCode). $log" }
    if (@(Get-ChildItem -LiteralPath $out.FullName -Filter '*.png' -File).Count -ne 10) {
        throw "R3 impact screenshots are incomplete. $log"
    }
}
finally {
    if (-not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(3000)) { $process.Kill() }
    }
    $process.Dispose()
}
