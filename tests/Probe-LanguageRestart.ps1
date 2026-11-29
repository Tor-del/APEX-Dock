param([string]$DockExe = "$PSScriptRoot\..\artifacts\app\ApexDock.exe")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class RestartProbeNative {
 public delegate bool EnumProc(IntPtr window, IntPtr parameter);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
 public static IntPtr Find(int pid,string name) { IntPtr result=IntPtr.Zero; EnumWindows((window,parameter)=> { uint id; GetWindowThreadProcessId(window,out id); if(id!=pid)return true; var text=new StringBuilder(256);GetWindowText(window,text,256); if(text.ToString()==name){result=window;return false;}return true;},IntPtr.Zero);return result; }
 [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr wp, IntPtr lp);
}
'@
$executable = [IO.Path]::GetFullPath($DockExe)
$data = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot ('..\artifacts\restart-probe\' + [guid]::NewGuid().ToString('N'))))
New-Item -ItemType Directory -Path $data | Out-Null
@{ ShowClock=$true; Reminders=@(@{ Id='restart-sentinel'; Label='Keep this timer'; Kind='timer'; Due=[DateTimeOffset]::Now.AddHours(1).ToString('O'); TimerDuration='01:00:00' }) } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $data 'settings.json')
Set-Content -LiteralPath (Join-Path $data 'language.ini') -Value 'ru'
function Wait-Window([int]$TargetProcess, [string]$Name) {
 $wait=[Diagnostics.Stopwatch]::StartNew()
 while($wait.ElapsedMilliseconds -lt 8000) { $handle=[RestartProbeNative]::Find($TargetProcess,$Name); if($handle -ne [IntPtr]::Zero){return [System.Windows.Automation.AutomationElement]::FromHandle($handle)}; Start-Sleep -Milliseconds 80 }
 throw "Window did not appear: $Name"
}
function Find-Id($Root,[string]$Id) { $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)) }
function Invoke-Element($Element) { ([System.Windows.Automation.InvokePattern]$Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke() }
$start=[Diagnostics.ProcessStartInfo]::new($executable); $start.UseShellExecute=$false; $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden; $start.Environment['APEX_DOCK_DATA_DIR']=$data
$process=[Diagnostics.Process]::Start($start); $replacement=$null; $job=$null
try {
 $main=Wait-Window $process.Id 'APEX Dock'; Invoke-Element (Find-Id $main 'SettingsButton')
 $settings=Wait-Window $process.Id 'APEX Dock — настройки'
 $tab=$settings.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.AndCondition]::new([System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'Язык'),[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
 ([System.Windows.Automation.SelectionItemPattern]$tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
 $combo=Find-Id $settings 'Language'; ([System.Windows.Automation.ExpandCollapsePattern]$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)).Expand()
 $english=$combo.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'English'))
 if(-not $english){throw 'English language choice is missing.'}
 $job=Start-ThreadJob -ArgumentList $english -ScriptBlock {param($item) ([System.Windows.Automation.SelectionItemPattern]$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()}
 $prompt=Wait-Window $process.Id 'Перезапустить APEX Dock?'; Invoke-Element (Find-Id $prompt 'RestartForLanguage')
 if(-not $process.WaitForExit(8000)){throw 'Original process did not exit after Restart.'}
 $wait=[Diagnostics.Stopwatch]::StartNew()
 while($wait.ElapsedMilliseconds -lt 8000) { $replacement=Get-Process ApexDock -ErrorAction SilentlyContinue | Where-Object { $_.Id -ne $process.Id -and $_.Path -eq $executable } | Select-Object -First 1; if($replacement){break}; Start-Sleep -Milliseconds 80 }
 if(-not $replacement){throw 'A replacement process did not start.'}
 $main=Wait-Window $replacement.Id 'APEX Dock'; Invoke-Element (Find-Id $main 'SettingsButton'); $settings=Wait-Window $replacement.Id 'APEX Dock — settings'
 $saved=Get-Content -LiteralPath (Join-Path $data 'settings.json') -Raw | ConvertFrom-Json
 if(-not $saved.ShowClock -or $saved.Reminders[0].Label -ne 'Keep this timer'){throw 'Preferences or timer were lost during restart.'}
 ([System.Windows.Automation.WindowPattern]$settings.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)).Close()
 [void][RestartProbeNative]::PostMessage([IntPtr]$main.Current.NativeWindowHandle,0x10,[IntPtr]::Zero,[IntPtr]::Zero)
 if(-not $replacement.WaitForExit(5000)){throw 'Replacement process did not close normally.'}
 Write-Output 'PASS: modal language restart creates a new English process and preserves timer and clock preferences.'
} finally {
 if($job){$job | Wait-Job -Timeout 3 | Receive-Job -ErrorAction SilentlyContinue; $job | Remove-Job -Force}
 foreach($owned in @($replacement,$process)){if($owned){if(-not $owned.HasExited){$owned.Kill();$owned.WaitForExit()};$owned.Dispose()}}
}
