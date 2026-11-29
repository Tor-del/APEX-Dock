$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$identifier = [Guid]::NewGuid().ToString('N')
& (Join-Path $projectRoot 'installer\Build-Installer.ps1') -TestBuild -TestId $identifier -SkipPublish
if ($LASTEXITCODE -ne 0) { throw 'Test installer compilation failed.' }
$setup = Join-Path $projectRoot "artifacts\installer\ApexDock-Installer-Test-$identifier.exe"
$testRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot "artifacts\installer-smoke\$identifier"))
$allowedRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\installer-smoke')) + '\'
if (-not $testRoot.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Installer test path escaped the workspace.' }
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
$registryRoot = "Software\ApexDock.InstallerTests\$identifier"
function Invoke-TestExecutable([string]$File, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    $start.UseShellExecute = $false
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (-not $process.WaitForExit(60000)) { throw 'Installer smoke command did not finish within 60 seconds.' }
        if ($process.ExitCode -ne 0) { throw "Installer smoke command returned $($process.ExitCode): $File" }
    } finally { $process.Dispose() }
}
$results = @()
try {
    foreach ($withOptions in @($false, $true)) {
        $installDir = Join-Path $testRoot $(if ($withOptions) { 'Selected Options' } else { 'Defaults' })
        $resolved = [IO.Path]::GetFullPath($installDir)
        if (-not $resolved.StartsWith($testRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid isolated install directory.' }
        $taskArgument = if ($withOptions) { '/TASKS=autostart,cleaninstall' } else { '/TASKS=' }
        $fixture = Join-Path $resolved 'SettingsFixture'
        New-Item -ItemType Directory -Path (Join-Path $fixture 'Shortcuts') -Force | Out-Null
        Set-Content -LiteralPath (Join-Path $fixture 'settings.json') -Value '{"sentinel":true}' -Encoding utf8
        Set-Content -LiteralPath (Join-Path $fixture 'Shortcuts\old.lnk') -Value 'fixture' -Encoding utf8
        $language = if ($withOptions) { 'en' } else { 'ru' }
        Invoke-TestExecutable $setup @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOICONS',"/LANG=$language","/DIR=$resolved",$taskArgument,"/LOG=$testRoot\install-$withOptions.log")
        $exe = Join-Path $resolved 'ApexDock.exe'
        if (-not (Test-Path -LiteralPath $exe)) { throw 'Installed executable is missing.' }
        if (-not (Test-Path -LiteralPath (Join-Path $resolved 'coreclr.dll'))) { throw 'The installer payload lacks its bundled .NET runtime.' }
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($registryRoot + '\Run')
        try { $startup = if ($key) { $key.GetValue('ApexDock.Test') } else { $null } } finally { if ($key) { $key.Dispose() } }
        if ($withOptions -and $startup -ne ('"' + $exe + '"')) { throw 'Selected startup option was not registered correctly in the isolated test key.' }
        if (-not $withOptions -and $null -ne $startup) { throw 'Startup was enabled by default.' }
        $settingsRemain = Test-Path -LiteralPath (Join-Path $fixture 'settings.json')
        $shortcutRemains = Test-Path -LiteralPath (Join-Path $fixture 'Shortcuts\old.lnk')
        if ($settingsRemain -eq $withOptions -or $shortcutRemains -eq $withOptions) { throw 'Clean install did not match its selection.' }
        if ((Get-Content -Raw -LiteralPath (Join-Path $fixture 'language.ini')).Trim() -ne $language) { throw 'Installer did not pass its language to the app.' }
        if (-not $withOptions) {
            $env:APEX_DOCK_DATA_DIR = Join-Path $testRoot 'RuntimeFixture'
            New-Item -ItemType Directory -Path $env:APEX_DOCK_DATA_DIR -Force | Out-Null
            Copy-Item -LiteralPath (Join-Path $fixture 'language.ini') -Destination (Join-Path $env:APEX_DOCK_DATA_DIR 'language.ini')
            $env:APEX_DOCK_DIAGNOSTICS = Join-Path $testRoot 'runtime-diagnostics'
            Invoke-TestExecutable $exe @('--diagnose')
            if (-not (Test-Path -LiteralPath (Join-Path $env:APEX_DOCK_DIAGNOSTICS 'status.json'))) { throw 'Installed self-contained app did not complete startup.' }
        }
        # Inno deletes only files recorded by this fresh test installation; its path is checked above.
        Invoke-TestExecutable (Join-Path $resolved 'unins000.exe') @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/REMOVESETTINGS=$([int]$withOptions)","/LOG=$testRoot\uninstall-$withOptions.log")
        if (Test-Path -LiteralPath $exe) { throw 'Uninstaller left the application executable.' }
        $cleanupWait = [Diagnostics.Stopwatch]::StartNew()
        while ($withOptions -and (Test-Path -LiteralPath $fixture) -and $cleanupWait.ElapsedMilliseconds -lt 5000) { Start-Sleep -Milliseconds 100 }
        if ((Test-Path -LiteralPath $fixture) -eq $withOptions) { throw 'Uninstaller did not respect the remove-settings option.' }
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($registryRoot + '\Run')
        try { if ($key -and $key.GetValue('ApexDock.Test')) { throw 'Uninstaller left its isolated startup value.' } } finally { if ($key) { $key.Dispose() } }
        $results += [ordered]@{ SelectedOptions = $withOptions; StartupMatchesSelection = $true; CleanInstallMatchesSelection = $true; RemoveSettingsMatchesSelection = $true; LanguageMatchesInstaller = $true; BundledRuntime = $true; UninstallPassed = $true }
    }
    $results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $testRoot 'results.json') -Encoding utf8
    $results | ConvertTo-Json
    Write-Output "Installer smoke artifacts: $testRoot"
} finally {
    Remove-Item Env:APEX_DOCK_DATA_DIR -ErrorAction SilentlyContinue
    Remove-Item Env:APEX_DOCK_DIAGNOSTICS -ErrorAction SilentlyContinue
    # This GUID-specific registry subtree is only used by the dedicated test build.
    [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($registryRoot, $false)
}
