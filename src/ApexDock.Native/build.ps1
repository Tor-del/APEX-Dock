$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$visualStudio = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $visualStudio) { throw 'Install Visual Studio C++ Desktop tools and Windows 11 SDK to build ApexGlass.' }
$nativeRoot = $PSScriptRoot
New-Item -ItemType Directory -Path "$nativeRoot\bin" -Force | Out-Null
$buildCommand = '"' + $visualStudio + '\Common7\Tools\VsDevCmd.bat" -no_logo -arch=x64 -host_arch=x64 && cl.exe /nologo /LD /std:c++20 /EHsc /MT /O2 /DWIN32_LEAN_AND_MEAN /DNOMINMAX "' + $nativeRoot + '\Glass.cpp" /Fo"' + $nativeRoot + '\bin\Glass.obj" /link windowsapp.lib d2d1.lib dxguid.lib dwmapi.lib user32.lib /OUT:"' + $nativeRoot + '\bin\ApexGlass.dll" /IMPLIB:"' + $nativeRoot + '\bin\ApexGlass.lib"'
& cmd.exe /d /s /c $buildCommand
if ($LASTEXITCODE -ne 0) { throw 'Native glass build failed.' }

