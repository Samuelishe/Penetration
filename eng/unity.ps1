#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Import', 'EditMode', 'PlayMode', 'Build', 'SyncRider')]
    [string]$Action,

    [string]$UnityEditor = $env:PENETRATION_UNITY_EDITOR,

    [string]$TestFilter,

    [ValidateRange(1, 32)]
    [int]$Workers = 2,

    [ValidateRange(1, 120)]
    [int]$TimeoutMinutes = 20
)

$ErrorActionPreference = 'Stop'
$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$versionFile = Join-Path $projectRoot 'ProjectSettings/ProjectVersion.txt'
if (-not (Test-Path -LiteralPath $versionFile -PathType Leaf)) {
    throw "В корне проекта отсутствует $versionFile. Сначала создайте и импортируйте проект Unity."
}

$versionLine = Select-String -LiteralPath $versionFile -Pattern '^m_EditorVersion:\s*(\S+)\s*$'
if (-not $versionLine) {
    throw "Версия редактора не найдена в $versionFile."
}
$version = $versionLine.Matches[0].Groups[1].Value
if (-not $UnityEditor) {
    $UnityEditor = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$version/Editor/Unity.exe"
}
if (-not (Test-Path -LiteralPath $UnityEditor -PathType Leaf)) {
    throw "Unity $version не найден по пути '$UnityEditor'. Передайте -UnityEditor с путём к установленному Unity.exe."
}
$reportedVersion = (Get-Item -LiteralPath $UnityEditor).VersionInfo.ProductVersion
if ($reportedVersion -match '^\d+\.\d+\.\d+[a-z]\d+' -and $Matches[0] -ne $version) {
    throw "В проекте закреплён Unity $version. Выбранный редактор сообщает версию $reportedVersion."
}

$timestamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$runDirectory = New-Item -ItemType Directory -Path (Join-Path $projectRoot "out/$Action/$timestamp-$PID")
$editorLog = Join-Path $runDirectory.FullName 'Editor.log'
$testResults = Join-Path $runDirectory.FullName "$Action.xml"
$player = Join-Path $runDirectory.FullName 'Penetration.exe'
$unityArguments = @(
    '-batchmode', '-nographics', '-projectPath', "`"$projectRoot`"",
    '-buildTarget', 'win64', '-job-worker-count', $Workers, '-logFile', "`"$editorLog`""
)

switch ($Action) {
    'Import' { $unityArguments += '-quit' }
    { $_ -in 'EditMode', 'PlayMode' } { $unityArguments += @('-runTests', '-testPlatform', $Action, '-testResults', "`"$testResults`"") }
    'Build' { $unityArguments += @('-quit', '-standaloneBuildSubtarget', 'Player', '-buildWindows64Player', "`"$player`"") }
    'SyncRider' { $unityArguments += @('-quit', '-executeMethod', 'Packages.Rider.Editor.RiderScriptEditor.SyncSolution') }
}

if ($TestFilter -and $Action -in @('EditMode', 'PlayMode')) {
    $unityArguments += @('-testFilter', ('"{0}"' -f $TestFilter))
}

Write-Host "& `"$UnityEditor`" $($unityArguments -join ' ')"
Write-Host "Лог Unity: $editorLog"
$process = Start-Process -FilePath $UnityEditor -ArgumentList $unityArguments -PassThru -WindowStyle Hidden
try {
    if (-not $process.WaitForExit($TimeoutMinutes * 60000)) {
        $process.Kill($true)
        throw "Unity превысил таймаут $TimeoutMinutes мин. Лог: $editorLog"
    }
    $unityExit = $process.ExitCode
}
finally {
    $process.Dispose()
}

Write-Host "Код выхода Unity: $unityExit"
if ($unityExit -ne 0) {
    exit $unityExit
}
if (-not (Test-Path -LiteralPath $editorLog -PathType Leaf)) {
    throw "Unity завершился без лога $editorLog."
}

switch ($Action) {
    { $_ -in 'EditMode', 'PlayMode' } {
        if (-not (Test-Path -LiteralPath $testResults -PathType Leaf)) {
            throw "Unity завершился без отчёта $testResults."
        }
        [xml]$report = Get-Content -LiteralPath $testResults -Raw
        $testRun = $report.'test-run'
        if ($testRun.result -cne 'Passed' -or [int]$testRun.passed -lt 1) {
            throw "Нет успешного прогона $Action. Отчёт: $testResults"
        }
        Write-Host "Пройдено $($testRun.passed) тестов. Отчёт: $testResults"
    }
    'Build' {
        foreach ($relativePath in @('Penetration.exe', 'UnityPlayer.dll', 'Penetration_Data/globalgamemanagers')) {
            $artifact = Join-Path $runDirectory.FullName $relativePath
            if (-not (Test-Path -LiteralPath $artifact -PathType Leaf) -or (Get-Item -LiteralPath $artifact).Length -eq 0) {
                throw "Сборка неполная. Отсутствует непустой файл $artifact."
            }
        }
        Write-Host "Windows x64 Player: $player"
    }
    'SyncRider' {
        $solution = Join-Path $projectRoot 'Penetration.sln'
        if (-not (Test-Path -LiteralPath $solution -PathType Leaf) -or
            -not (Select-String -LiteralPath $solution -Pattern '^Project\(' -Quiet)) {
            throw "Unity не сгенерировал решение Rider с проектами. Лог: $editorLog"
        }
        Write-Host "Решение Unity для Rider: $solution"
    }
}
