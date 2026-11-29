param([string]$DockExe = "$PSScriptRoot\..\artifacts\app\ApexDock.exe")
$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class FirstRunProbe {
 public delegate bool EnumProc(IntPtr h, IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc f, IntPtr p);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder t, int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder t, int n);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
 public static IntPtr Find(int pid, bool dialog) { IntPtr result=IntPtr.Zero; EnumWindows((h,p)=> { uint id; GetWindowThreadProcessId(h,out id); var s=new StringBuilder(256); GetClassName(h,s,256); if (id==pid && (s.ToString()=="#32770")==dialog) { var t=new StringBuilder(256); GetWindowText(h,t,256); if(t.ToString()=="APEX Dock") {result=h;return false;} } return true; },IntPtr.Zero); return result; }
 public static string Text(IntPtr h) { var result=new List<string>(); EnumChildWindows(h,(child,p)=> {var s=new StringBuilder(1024);GetWindowText(child,s,1024);result.Add(s.ToString());return true;},IntPtr.Zero); return string.Join(" ",result); }
}
'@ | Out-Null
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\artifacts\first-run-probe\' + [Guid]::NewGuid().ToString('N'))))
New-Item -ItemType Directory -Path $root -Force | Out-Null
foreach ($language in @('ru', 'en')) {
 $data = Join-Path $root $language
 New-Item -ItemType Directory -Path $data -Force | Out-Null
 Set-Content -LiteralPath (Join-Path $data 'language.ini') -Value $language -Encoding ascii
 for ($run = 1; $run -le 2; $run++) {
  $start = [Diagnostics.ProcessStartInfo]::new([IO.Path]::GetFullPath($DockExe)); $start.UseShellExecute=$false; $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden; $start.Environment['APEX_DOCK_DATA_DIR']=$data
  $process = [Diagnostics.Process]::Start($start)
  try {
   $wait=[Diagnostics.Stopwatch]::StartNew(); $dialog=[IntPtr]::Zero
   while($wait.ElapsedMilliseconds -lt 3500) { $dialog=[FirstRunProbe]::Find($process.Id,$true); if($dialog -ne [IntPtr]::Zero) {break}; Start-Sleep -Milliseconds 100 }
   if($run -eq 1) {
    if($dialog -eq [IntPtr]::Zero) {throw 'First launch did not offer taskbar import.'}
    $text=[FirstRunProbe]::Text($dialog)
    $expected=if($language -eq 'ru') {'Импортировать ярлыки'} else {'Import shortcuts'}
    if(-not $text.Contains($expected)) {throw "Wrong first-launch language: $text"}
    [void][FirstRunProbe]::PostMessage($dialog,0x111,[IntPtr]7,[IntPtr]::Zero)
    Start-Sleep -Milliseconds 200
   } elseif($dialog -ne [IntPtr]::Zero) {throw 'Import was offered again after the first-launch decline.'}
   $main=[FirstRunProbe]::Find($process.Id,$false); if($main -eq [IntPtr]::Zero) {throw 'Dock did not start.'}
   [void][FirstRunProbe]::PostMessage($main,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
   if(-not $process.WaitForExit(5000)) {throw 'Isolated dock did not close.'}
  } finally {if(-not $process.HasExited) {$process.Kill();$process.WaitForExit()};$process.Dispose()}
 }
 Write-Output "PASS: $language first-launch import prompt, decline and subsequent launch."
}
