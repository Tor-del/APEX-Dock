param([string]$DockExe = "$PSScriptRoot\..\artifacts\app\ApexDock.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ResetProbeNative {
 [StructLayout(LayoutKind.Sequential)] public struct Point {public int X,Y;}
 [StructLayout(LayoutKind.Sequential)] public struct Rect {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)] public struct Monitor {public int Size;public Rect Bounds,Work;public int Flags;}
 [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point,int flags);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h,ref Monitor monitor);
 [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 public static string WorkArea(){var previous=SetThreadDpiAwarenessContext(new IntPtr(-4));try{var data=new Monitor{Size=Marshal.SizeOf<Monitor>()};GetMonitorInfo(MonitorFromPoint(new Point{X=100,Y=100},2),ref data);return $"{data.Work.Left},{data.Work.Top},{data.Work.Right},{data.Work.Bottom}";}finally{SetThreadDpiAwarenessContext(previous);}}
 public delegate bool EnumProc(IntPtr h,IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f,IntPtr p);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder t,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder t,int n);
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public static IntPtr Find(int pid,string title,bool messageBox=false) {IntPtr result=IntPtr.Zero;EnumWindows((h,p)=>{uint id;GetWindowThreadProcessId(h,out id);if(id!=pid)return true;var text=new StringBuilder(256);GetWindowText(h,text,256);var cls=new StringBuilder(256);GetClassName(h,cls,256);if(text.ToString()==title && (!messageBox||cls.ToString()=="#32770")){result=h;return false;}return true;},IntPtr.Zero);return result;}
}
'@
function Wait-Window([int]$Target,[string]$Title,[bool]$MessageBox=$false) {
 $wait=[Diagnostics.Stopwatch]::StartNew();while($wait.ElapsedMilliseconds -lt 10000){$handle=[ResetProbeNative]::Find($Target,$Title,$MessageBox);if($handle -ne [IntPtr]::Zero){return $handle};Start-Sleep -Milliseconds 80};throw "Missing reset-probe window: $Title"
}
function Find-Id($Root,[string]$Id) { $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)) }
function Invoke-Element($Element) { ([System.Windows.Automation.InvokePattern]$Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke() }
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\artifacts\reset-probe\'+[guid]::NewGuid().ToString('N'))))
New-Item -ItemType Directory -Path (Join-Path $root 'Profiles\Second'),(Join-Path $root 'Sounds'),(Join-Path $root 'Shortcuts') -Force | Out-Null
foreach($file in @('Profiles\Second\settings.json','Sounds\custom.wav','Shortcuts\old.url')){Set-Content -LiteralPath (Join-Path $root $file) -Value 'reset sentinel'}
[IO.File]::SetAttributes((Join-Path $root 'Shortcuts\old.url'), [IO.FileAttributes]::ReadOnly)
Set-Content -LiteralPath (Join-Path $root 'settings.json') -Value '{"ShowClock":true,"X":0,"ReserveScreenEdge":true,"SkippedReleaseTag":"v100.0.0","Reminders":[{"Id":"reset-sentinel","Label":"Should disappear","Kind":"timer","Due":"2099-01-01T12:00:00+02:00"}]}'
Set-Content -LiteralPath (Join-Path $root 'language.ini') -Value 'ru'
$exe=[IO.Path]::GetFullPath($DockExe);$start=[Diagnostics.ProcessStartInfo]::new($exe);$start.UseShellExecute=$false;$start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden;$start.Environment['APEX_DOCK_DATA_DIR']=$root
$beforeArea=[ResetProbeNative]::WorkArea();$process=[Diagnostics.Process]::Start($start);$replacement=$null
try {
 $main=[System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $process.Id 'APEX Dock'));Invoke-Element (Find-Id $main 'SettingsButton')
 $settings=[System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $process.Id 'APEX Dock — настройки'))
 $about=$settings.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.AndCondition]::new([System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'О программе'),[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
 ([System.Windows.Automation.SelectionItemPattern]$about.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
 Invoke-Element (Find-Id $settings 'ResetAllSettings')
 $confirm=[System.Windows.Automation.AutomationElement]::FromHandle((Wait-Window $process.Id 'Сброс всех настроек'));Invoke-Element (Find-Id $confirm 'ConfirmResetSettings')
 if(-not $process.WaitForExit(8000)){throw 'Reset did not stop the original process.'}
 $wait=[Diagnostics.Stopwatch]::StartNew();while($wait.ElapsedMilliseconds -lt 8000){$child=Get-CimInstance Win32_Process -Filter "Name='ApexDock.exe'" | Where-Object ParentProcessId -eq $process.Id | Select-Object -First 1;if($child){$replacement=Get-Process -Id $child.ProcessId;break};Start-Sleep -Milliseconds 80}
 if(-not $replacement -or $replacement.Path -ne $exe){throw 'Reset did not start its replacement process.'}
 $prompt=Wait-Window $replacement.Id 'APEX Dock' $true;[void][ResetProbeNative]::PostMessage($prompt,0x111,[IntPtr]7,[IntPtr]::Zero);Start-Sleep -Milliseconds 200
 $saved=Get-Content -LiteralPath (Join-Path $root 'settings.json') -Raw | ConvertFrom-Json
 if($saved.Reminders.Count -ne 0 -or $saved.Pins.Count -ne 0 -or $saved.ShowClock -or $saved.SkippedReleaseTag){throw 'Reset retained old user settings.'}
 foreach($file in @('Profiles\Second\settings.json','Sounds\custom.wav','Shortcuts\old.url')){if(Test-Path -LiteralPath (Join-Path $root $file)){throw "Reset retained $file"}}
 $settle=[Diagnostics.Stopwatch]::StartNew();while([ResetProbeNative]::WorkArea() -ne $beforeArea -and $settle.ElapsedMilliseconds -lt 3000){Start-Sleep -Milliseconds 80}
 if([ResetProbeNative]::WorkArea() -ne $beforeArea){throw ('Reset failed to release the old AppBar reservation: before='+$beforeArea+' after='+[ResetProbeNative]::WorkArea())}
 $window=Wait-Window $replacement.Id 'APEX Dock';[void][ResetProbeNative]::PostMessage($window,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
 if(-not $replacement.WaitForExit(5000)){throw 'Reset replacement did not close normally.'}
 Write-Output 'PASS: reset removes every profile, read-only shortcuts, sounds and reminders; releases AppBar space; restart offers first-run import and saves clean defaults.'
} finally {foreach($owned in @($replacement,$process)){if($owned){if(-not $owned.HasExited){$owned.Kill();$owned.WaitForExit()};$owned.Dispose()}}}
