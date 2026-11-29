param([string]$Tag = '', [switch]$SkipChecks)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$project = Get-Content -LiteralPath (Join-Path $root 'src\ApexDock\ApexDock.csproj') -Raw
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must use major.minor.patch.' }
if ($Tag -and $Tag -cne "v$version") { throw "Tag $Tag does not match project version v$version." }
if (-not $SkipChecks) {
    & dotnet run --project (Join-Path $root 'tests\ApexDock.Checks\ApexDock.Checks.csproj') -c Release -- --ci
    if ($LASTEXITCODE -ne 0) { throw 'Checks failed.' }
}
& (Join-Path $root 'installer\Build-Installer.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed.' }
$output = Join-Path $root 'artifacts\release'; New-Item -ItemType Directory -Path $output -Force | Out-Null
Get-ChildItem -LiteralPath $output -File | Where-Object Name -match '^ApexDock-(Setup|Portable)-\d+\.\d+\.\d+-x64\.(exe|zip)$' | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
$installer = Join-Path $output "ApexDock-Setup-$version-x64.exe"
Copy-Item -LiteralPath (Join-Path $root "artifacts\installer\ApexDock-Setup-$version-x64.exe") -Destination $installer -Force
$portable = Join-Path $output "ApexDock-Portable-$version-x64.zip"
Compress-Archive -Path (Join-Path $root 'artifacts\installer-payload\*') -DestinationPath $portable -Force
$hashes = @($installer, $portable) | ForEach-Object { $hash = Get-FileHash -LiteralPath $_ -Algorithm SHA256; $hash.Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($_) }
[IO.File]::WriteAllLines((Join-Path $output 'SHA256SUMS.txt'), $hashes, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath (Join-Path $root 'RELEASE_NOTES.md') -Destination (Join-Path $output 'RELEASE_NOTES.md') -Force
Write-Output "Release ${version}: $output"
