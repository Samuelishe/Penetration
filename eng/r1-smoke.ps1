#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Player, [switch]$R2)

$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Player).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$series = if ($R2) { 'R2Player' } else { 'R1Player' }
$out = New-Item -ItemType Directory -Path (Join-Path $root "out/$series/$(Get-Date -Format yyyyMMdd-HHmmss-fff)-$PID")
$log = Join-Path $out.FullName 'Player.log'
Add-Type -AssemblyName System.Windows.Forms

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class R1Window
{
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr target);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr target, int command);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr target);
    [DllImport("user32.dll")] private static extern IntPtr SetActiveWindow(IntPtr target);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint own, uint other, bool attach);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out Message message, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapping);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, ref Input input, int size);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, int data, UIntPtr extra);

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public IntPtr Window;
        public uint Id;
        public UIntPtr W;
        public IntPtr L;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Key, Scan;
        public uint Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public UIntPtr Extra;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] private MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    public static bool Key(byte key, bool down)
    {
        var scan = (ushort)MapVirtualKey(key, 0);
        var input = new Input
        {
            Type = 1,
            Data = new InputData { Keyboard = new KeyboardInput
            {
                Scan = scan, Flags = down ? 8u : 10u
            }}
        };
        return scan != 0 && SendInput(1, ref input, Marshal.SizeOf<Input>()) == 1;
    }

    public static void Activate(IntPtr target)
    {
        ShowWindow(target, 9);
        if (SetForegroundWindow(target) && GetForegroundWindow() == target) return;
        PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
        var own = GetCurrentThreadId();
        var active = GetWindowThreadProcessId(GetForegroundWindow(), out _);
        var window = GetWindowThreadProcessId(target, out _);
        var attachActive = active != 0 && active != own && AttachThreadInput(own, active, true);
        var attachTarget = window != 0 && window != own && window != active && AttachThreadInput(own, window, true);
        try
        {
            BringWindowToTop(target);
            SetActiveWindow(target);
            SetForegroundWindow(target);
        }
        finally
        {
            if (attachTarget) AttachThreadInput(own, window, false);
            if (attachActive) AttachThreadInput(own, active, false);
        }
    }
}
'@

function Wait-File($path, [int]$seconds) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while (-not (Test-Path -LiteralPath $path)) {
        if ($process.HasExited -or (Get-Date) -gt $deadline) { throw "Player завершился или не ответил. $log" }
        Start-Sleep -Milliseconds 100
    }
}

function Set-PlayerForeground {
    for ($attempt = 0; $attempt -lt 5 -and [R1Window]::GetForegroundWindow() -ne $window; $attempt++) {
        [R1Window]::Activate($window)
        Start-Sleep -Milliseconds 250
    }
    if ([R1Window]::GetForegroundWindow() -ne $window) {
        throw "Окно запущенного Player недоступно для клавиатуры и мыши. $log"
    }
}

function Send-Key([byte]$key, [bool]$down) {
    if ([R1Window]::GetForegroundWindow() -ne $window) { throw 'Player потерял фокус во время ввода.' }
    if (-not [R1Window]::Key($key, $down)) { throw "Windows отклонила клавишу $key." }
    if ($down) { [void]$held.Add($key) } else { [void]$held.Remove($key) }
}

function Send-Tap([byte]$key) {
    Send-Key $key $true
    Start-Sleep -Milliseconds 310
    Send-Key $key $false
}

function Send-Mouse([uint32]$flags, [int]$x = 0, [int]$y = 0, [int]$data = 0) {
    if ([R1Window]::GetForegroundWindow() -ne $window) { throw 'Player потерял фокус во время ввода.' }
    [R1Window]::mouse_event($flags, $x, $y, $data, [UIntPtr]::Zero)
}

function Capture-Cursor {
    Send-Mouse 2
    Start-Sleep -Milliseconds 100
    Send-Mouse 4
}

function Verify-FocusSwitch {
    $focusWindow = [System.Windows.Forms.Form]::new()
    try {
        $focusWindow.Text = 'Penetration! — проверка фокуса'
        $focusWindow.StartPosition = 'CenterScreen'
        $focusWindow.ShowInTaskbar = $false
        $focusWindow.Width = 340
        $focusWindow.Height = 88
        $focusWindow.Show()
        [R1Window]::Activate($focusWindow.Handle)
        [System.Windows.Forms.Application]::DoEvents()
        if ([R1Window]::GetForegroundWindow() -ne $focusWindow.Handle) {
            throw "Не удалось перевести фокус с Player на окно проверки. $log"
        }
        for ($index = 0; $index -lt 16; $index++) {
            Start-Sleep -Milliseconds 100
            [System.Windows.Forms.Application]::DoEvents()
            if ([R1Window]::GetForegroundWindow() -ne $focusWindow.Handle) {
                throw "Окно проверки потеряло фокус раньше времени. $log"
            }
        }
        Set-PlayerForeground
    }
    finally {
        $focusWindow.Dispose()
    }
}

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
