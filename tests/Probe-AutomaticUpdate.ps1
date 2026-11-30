$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$identifier = [Guid]::NewGuid().ToString('N')
$testRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts\automatic-update-smoke\$identifier"))
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\automatic-update-smoke')) + '\'
if (-not $testRoot.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Update test escaped the workspace.' }
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
& (Join-Path $projectRoot 'installer\Build-Installer.ps1') -TestBuild -TestId $identifier -SkipPublish
if ($LASTEXITCODE -ne 0) { throw 'Test installer compilation failed.' }
$setup = Join-Path $projectRoot "artifacts\installer\ApexDock-Installer-Test-$identifier.exe"
$installDir = Join-Path $testRoot 'Installed Dock'
$exe = Join-Path $installDir 'ApexDock.exe'
$profile = Join-Path $installDir 'SettingsFixture'
$stageFile = Join-Path $testRoot 'stage.txt'
$registryRoot = "Software\ApexDock.InstallerTests\$identifier"
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class UpdateProbeWindow {
    public delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr window, StringBuilder title, int count);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    public static IntPtr Find(int process) {
        IntPtr result = IntPtr.Zero;
        EnumWindows((window, parameter) => { uint owner; GetWindowThreadProcessId(window, out owner); var title = new StringBuilder(100); GetWindowText(window, title, title.Capacity); if (owner == process && title.ToString() == "APEX Dock") { result = window; return false; } return true; }, IntPtr.Zero);
        return result;
    }
}
'@
function Run-Tool([string]$File, [string[]]$Arguments) {
    $info = [Diagnostics.ProcessStartInfo]::new($File)
    $info.UseShellExecute = $false; $info.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($argument in $Arguments) { $info.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($info)
    try {
        if (-not $process.WaitForExit(60000)) { throw 'Update fixture command timed out.' }
        if ($process.ExitCode -ne 0) { throw "Update fixture command failed: $($process.ExitCode)." }
    } finally { $process.Dispose() }
}
$previousProfile = $env:APEX_DOCK_DATA_DIR
$app = $null
try {
    Run-Tool $setup @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/NOICONS', '/LANG=ru', "/DIR=$installDir", '/TASKS=autostart', "/LOG=$testRoot\baseline.log")
    New-Item -ItemType Directory -Path (Join-Path $profile 'Shortcuts') -Force | Out-Null
    [IO.File]::WriteAllText((Join-Path $profile 'settings.json'), '{"ShowClock":true,"TimerVolume":23,"Theme":"dark","Reminders":[{"Id":"update-fixture","Label":"Preserved timer","Kind":"timer","Due":"2099-01-01T00:00:00+00:00","TimerDuration":"00:03:00","RepeatSound":false}]}')
    [IO.File]::WriteAllText((Join-Path $profile 'Shortcuts\sentinel.txt'), 'preserve me')
    # An invalid old DLL proves the helper replaces files before attempting to relaunch.
    [IO.File]::WriteAllText((Join-Path $installDir 'ApexDock.dll'), 'old version fixture')
    $env:APEX_DOCK_DATA_DIR = $profile
    Run-Tool (Join-Path $projectRoot 'tests\ApexDock.Checks\bin\Release\net10.0-windows\ApexDock.Checks.exe') @('--update-handoff-fixture', $setup, $exe, $stageFile)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.ElapsedMilliseconds -lt 60000) {
        $app = Get-Process ApexDock -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | Select-Object -First 1
        if ($app -and [UpdateProbeWindow]::Find($app.Id) -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 200
    }
    if (-not $app -or $app.HasExited -or [UpdateProbeWindow]::Find($app.Id) -eq [IntPtr]::Zero) { throw "Updated app did not start. Staging: $(Get-Content -LiteralPath $stageFile -Raw)" }
    [xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'src\ApexDock\ApexDock.csproj') -Raw
    $version = [string]$project.Project.PropertyGroup.Version
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $installDir 'ApexDock.dll')).ProductVersion -notlike "$version*") { throw 'The installed version does not match the release.' }
    [void][UpdateProbeWindow]::PostMessage([UpdateProbeWindow]::Find($app.Id), 0x10, [IntPtr]::Zero, [IntPtr]::Zero)
    if (-not $app.WaitForExit(10000)) { throw 'Updated app did not close normally.' }
    $settings = Get-Content -LiteralPath (Join-Path $profile 'settings.json') -Raw | ConvertFrom-Json
    if ($settings.TimerVolume -ne 23 -or -not $settings.ShowClock -or $settings.Reminders[0].Label -ne 'Preserved timer' -or $settings.Reminders[0].RepeatSound) { throw 'Automatic update lost saved settings or timer preferences.' }
    if ((Get-Content -LiteralPath (Join-Path $profile 'language.ini') -Raw).Trim() -ne 'ru' -or -not (Test-Path -LiteralPath (Join-Path $profile 'Shortcuts\sentinel.txt'))) { throw 'Automatic update lost language or shortcuts.' }
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($registryRoot + '\Run')
    try { if (-not $key -or $key.GetValue('ApexDock.Test') -ne ('"' + $exe + '"')) { throw 'Automatic update changed the startup preference.' } }
    finally { if ($key) { $key.Dispose() } }
    $stage = (Get-Content -LiteralPath $stageFile -Raw).Trim()
    $cleanup = [Diagnostics.Stopwatch]::StartNew()
    while ((Test-Path -LiteralPath $stage) -and $cleanup.ElapsedMilliseconds -lt 5000) { Start-Sleep -Milliseconds 100 }
    if (Test-Path -LiteralPath $stage) { throw "Successful update did not clean up staging: $stage" }
    Write-Output 'PASS: real installer replaced old files, relaunched the new version, preserved settings, timers, language, shortcuts and startup, and cleaned staging.'
} finally {
    if ($app -and -not $app.HasExited) { [void][UpdateProbeWindow]::PostMessage([UpdateProbeWindow]::Find($app.Id), 0x10, [IntPtr]::Zero, [IntPtr]::Zero); if (-not $app.WaitForExit(5000)) { $app.Kill() } }
    if (Test-Path -LiteralPath (Join-Path $installDir 'unins000.exe')) {
        Run-Tool (Join-Path $installDir 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/REMOVESETTINGS=1', "/LOG=$testRoot\uninstall.log")
    }
    $env:APEX_DOCK_DATA_DIR = $previousProfile
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registryRoot, $false)
}
