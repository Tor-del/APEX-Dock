param([Parameter(Mandatory)][string]$TestInstaller)
$ErrorActionPreference = 'Stop'
$setup = [IO.Path]::GetFullPath($TestInstaller)
if ([IO.Path]::GetFileName($setup) -notmatch '^ApexDock-Installer-Test-[a-f0-9]{32}\.exe$') { throw 'Only a dedicated isolated test installer is allowed.' }
$output = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\artifacts\installer-ui\' + [Guid]::NewGuid().ToString('N'))))
$installDir = Join-Path $output 'Application'
New-Item -ItemType Directory -Path $output -Force | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class InstallerVisualProbe {
 public delegate bool EnumProc(IntPtr h, IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f,IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h,EnumProc f,IntPtr p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int n);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out Rect r);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [StructLayout(LayoutKind.Sequential)] public struct Rect {public int Left,Top,Right,Bottom;}
 public static string Text(IntPtr h) {var s=new StringBuilder(1024);GetWindowText(h,s,1024);return s.ToString();}
 public static IntPtr Find(string text) {IntPtr found=IntPtr.Zero;EnumWindows((h,p)=>{if(IsWindowVisible(h)&&Text(h).Contains(text)){found=h;return false;}return true;},IntPtr.Zero);return found;}
 public static IntPtr Button(IntPtr parent,string text) {IntPtr found=IntPtr.Zero;EnumChildWindows(parent,(h,p)=>{if(IsWindowVisible(h)&&Text(h).Replace("&","").Trim().TrimEnd('>',' ')==text.Trim().TrimEnd('>',' ')){found=h;return false;}return true;},IntPtr.Zero);return found;}
 public static string Children(IntPtr h) {var result=new List<string>();EnumChildWindows(h,(c,p)=>{result.Add(Text(c));return true;},IntPtr.Zero);return string.Join(" | ",result);}
}
'@ | Out-Null
[void][InstallerVisualProbe]::SetThreadDpiAwarenessContext([IntPtr](-4))
function Run-Tool([string]$file, [string[]]$arguments, [switch]$Wait) {
 $info = [Diagnostics.ProcessStartInfo]::new($file); $info.UseShellExecute=$false; $info.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
 foreach($arg in $arguments){$info.ArgumentList.Add($arg)}
 $process=[Diagnostics.Process]::Start($info)
 if($Wait){if(-not $process.WaitForExit(60000) -or $process.ExitCode -ne 0){throw 'Installer UI fixture command failed.'};$process.Dispose()} else {$process.Dispose()}
}
function Wait-Window([string]$text) {
 $watch=[Diagnostics.Stopwatch]::StartNew()
 while($watch.ElapsedMilliseconds -lt 8000){$window=[InstallerVisualProbe]::Find($text);if($window -ne [IntPtr]::Zero){return $window};Start-Sleep -Milliseconds 100}
 throw "Window not found: $text"
}
function Capture([IntPtr]$window,[string]$name) {
 [void][InstallerVisualProbe]::SetWindowPos($window,[IntPtr](-1),140,90,0,0,0x11)
 Start-Sleep -Milliseconds 300
 $rect=[InstallerVisualProbe+Rect]::new();[void][InstallerVisualProbe]::GetWindowRect($window,[ref]$rect)
 $image=[Drawing.Bitmap]::new($rect.Right-$rect.Left,$rect.Bottom-$rect.Top);$graphics=[Drawing.Graphics]::FromImage($image)
 try{$graphics.CopyFromScreen($rect.Left,$rect.Top,0,0,$image.Size);$image.Save((Join-Path $output $name))}finally{$graphics.Dispose();$image.Dispose()}
}
function Click([IntPtr]$window,[string]$text) {
 $button=[InstallerVisualProbe]::Button($window,$text);if($button -eq [IntPtr]::Zero){throw "Button missing: $text. Controls: $([InstallerVisualProbe]::Children($window))"}
 [void][InstallerVisualProbe]::SendMessage($button,0xF5,[IntPtr]::Zero,[IntPtr]::Zero);Start-Sleep -Milliseconds 200
}
# Start only the test build, stop at its options page, then cancel.
$existing=[InstallerVisualProbe]::Find('Setup - APEX Dock Installer Test')
if($existing -ne [IntPtr]::Zero){[void][InstallerVisualProbe]::PostMessage($existing,0x10,[IntPtr]::Zero,[IntPtr]::Zero);Start-Sleep -Milliseconds 300;$confirmation=[InstallerVisualProbe]::Find('Exit Setup');if($confirmation -ne [IntPtr]::Zero){Click $confirmation 'Yes'};Start-Sleep -Milliseconds 300}
Run-Tool $setup @('/LANG=en',"/DIR=$installDir",'/TASKS=','/NOICONS')
$wizard=Wait-Window 'Setup - APEX Dock Installer Test'
Capture $wizard 'setup-destination.png'
Click $wizard 'Next >'
Capture $wizard 'setup-options.png'
[void][InstallerVisualProbe]::PostMessage($wizard,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
Start-Sleep -Milliseconds 250
$confirmation=[InstallerVisualProbe]::Find('Exit Setup');if($confirmation -ne [IntPtr]::Zero){Click $confirmation 'Yes'}
Start-Sleep -Milliseconds 300
# Install in the GUID fixture folder to inspect the new uninstall checkbox; cancel its dialog.
Run-Tool $setup @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LANG=en',"/DIR=$installDir",'/TASKS=','/NOICONS') -Wait
$uninstaller=Join-Path $installDir 'unins000.exe'
try {
 Run-Tool $uninstaller @()
 $dialog=Wait-Window 'Uninstall APEX Dock'
 Capture $dialog 'uninstall-options.png'
 Click $dialog 'Cancel'
} finally {
 Run-Tool $uninstaller @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/REMOVESETTINGS=1') -Wait
}
Write-Output "Installer UI screenshots: $output"
