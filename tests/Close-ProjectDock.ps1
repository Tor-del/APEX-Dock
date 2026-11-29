$ErrorActionPreference = 'Stop'
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class ProjectDockShutdown {
 public delegate bool EnumProc(IntPtr window, IntPtr parameter);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wp, IntPtr lp);
 public static void Close(int id) {
  EnumWindows((window,parameter) => {
   uint process; GetWindowThreadProcessId(window,out process);
   var title=new StringBuilder(128); GetWindowText(window,title,title.Capacity);
   if(process==id && title.ToString()=="APEX Dock") PostMessage(window,0x10,IntPtr.Zero,IntPtr.Zero);
   return true;
  },IntPtr.Zero);
 }
}
'@
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Get-Process ApexDock -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($projectRoot + '\', [StringComparison]::OrdinalIgnoreCase) } | ForEach-Object {
    [ProjectDockShutdown]::Close($_.Id)
    if (-not $_.WaitForExit(5000)) { throw "APEX Dock did not close normally. Close its dialog before testing." }
    Write-Output 'Closed the project dock normally.'
}
