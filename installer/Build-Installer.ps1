param([switch]$TestBuild, [string]$TestId = '', [switch]$SkipPublish)
$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'src\ApexDock\ApexDock.csproj') -Raw
$version = [string]$project.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Project version must use major.minor.patch.' }
$payload = Join-Path $projectRoot 'artifacts\installer-payload'
if (-not $SkipPublish) {
    & dotnet publish (Join-Path $projectRoot 'src\ApexDock\ApexDock.csproj') -c Release -r win-x64 --self-contained true -o $payload --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Self-contained publish failed.' }
}
$compiler = Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'
if (-not (Test-Path -LiteralPath $compiler)) { $compiler = (Get-Command ISCC -ErrorAction SilentlyContinue).Source }
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Install Inno Setup 7.' }
$source = Join-Path $PSScriptRoot 'ApexDock.iss'
$work = Join-Path $projectRoot 'artifacts\installer-work'
New-Item -ItemType Directory -Path $work -Force | Out-Null
$encodedSource = Join-Path $work 'ApexDock.iss'
[IO.File]::WriteAllText($encodedSource, [IO.File]::ReadAllText($source), [Text.UTF8Encoding]::new($true))
$compilerArgs = @('/Qp', "/DProjectDir=$projectRoot", "/DPayloadDir=$payload", "/DProductVersion=$version")
if ($TestBuild) {
    if ($TestId -notmatch '^[a-f0-9]{32}$') { throw 'A test build requires a fresh 32-character hexadecimal TestId.' }
    $compilerArgs += @('/DInstallerTest', "/DTestId=$TestId")
}
& $compiler @compilerArgs $encodedSource
if ($LASTEXITCODE -ne 0) { throw 'Installer compilation failed.' }
