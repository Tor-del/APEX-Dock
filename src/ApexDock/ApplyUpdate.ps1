$ErrorActionPreference = 'Stop'
$config = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'update.json') -Raw | ConvertFrom-Json
$parent = Get-Process -Id $config.ProcessId -ErrorAction SilentlyContinue
if ($parent -and $parent.StartTime.ToUniversalTime().Ticks -ne $config.ProcessStarted) { $parent = $null }
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'ready'), 'ready')
$success = $false
try {
    if ($parent -and -not $parent.WaitForExit(60000)) { throw 'APEX Dock did not exit in time.' }
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($config.Installer)
    try { $actual = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '') }
    finally { $stream.Dispose(); $algorithm.Dispose() }
    if ($actual -ine $config.Hash) { throw 'Installer checksum mismatch.' }
    $setupInfo = New-Object Diagnostics.ProcessStartInfo
    $setupInfo.FileName = $config.Installer
    $setupInfo.Arguments = $config.Arguments
    $setupInfo.UseShellExecute = $false
    $setupInfo.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $setup = [Diagnostics.Process]::Start($setupInfo)
    try {
        $setup.WaitForExit()
        if ($setup.ExitCode -ne 0) { throw "Installer exit code: $($setup.ExitCode)." }
    } finally { $setup.Dispose() }
    $success = $true
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'error.log')
    Add-Type -AssemblyName PresentationFramework
    [void][System.Windows.MessageBox]::Show($config.FailureMessage + $PSScriptRoot, 'APEX Dock')
} finally {
    if ($parent) { $parent.Dispose() }
    $appInfo = New-Object Diagnostics.ProcessStartInfo
    $appInfo.FileName = $config.Executable
    $appInfo.WorkingDirectory = [IO.Path]::GetDirectoryName($config.Executable)
    $appInfo.UseShellExecute = $false
    try { $app = [Diagnostics.Process]::Start($appInfo); $app.Dispose() }
    catch { $success = $false; $_ | Out-String | Add-Content -LiteralPath (Join-Path $PSScriptRoot 'error.log') }
    if ($success) {
        $stage = [IO.Path]::GetFullPath($PSScriptRoot)
        $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($stage.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($stage) -match '^ApexDock-Update-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
