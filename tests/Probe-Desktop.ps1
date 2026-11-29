param(
    [string]$DockExe = "$PSScriptRoot\..\src\ApexDock\bin\Debug\net10.0-windows\ApexDock.exe",
    [string]$OutputDirectory = "$PSScriptRoot\..\artifacts\desktop-probe"
)
$ErrorActionPreference = 'Stop'
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class DockProbeNative {
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc f, IntPtr p);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Point p);
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X,Y; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
    public static IntPtr FindDock(int processId) {
        IntPtr result = IntPtr.Zero;
        EnumWindows((h,p) => {
            uint ownPid; GetWindowThreadProcessId(h, out ownPid);
            var title = new StringBuilder(128); GetWindowText(h,title,title.Capacity);
            if (ownPid == processId && title.ToString()=="APEX Dock") { result = h; return false; }
            IntPtr view = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view==IntPtr.Zero) return true;
            IntPtr child = FindWindowEx(view, IntPtr.Zero, null, "APEX Dock");
            if (child==IntPtr.Zero) return true;
            uint pid; GetWindowThreadProcessId(child, out pid);
            if (pid != processId) return true;
            result=child; return false;
        },IntPtr.Zero);
        return result;
    }
}
'@
$results = @()
$oldDpiContext = [DockProbeNative]::SetThreadDpiAwarenessContext([IntPtr](-4))
foreach ($method in @('ToggleDesktop', 'MinimizeAll')) {
    # Establish a normal visible application before ToggleDesktop: otherwise the command
    # can restore an already-shown desktop instead of showing it, invalidating hit testing.
    $normalWindow = [Windows.Forms.Form]::new()
    $normalWindow.Text = 'APEX Dock desktop probe'
    $normalWindow.Width = 240
    $normalWindow.Height = 100
    $normalWindow.Show()
    $normalWindow.Activate()
    [Windows.Forms.Application]::DoEvents()
    $env:APEX_DOCK_DIAGNOSTICS = Join-Path $OutputDirectory $method
    $dockProcess = Start-Process -FilePath $DockExe -ArgumentList '--diagnose' -WindowStyle Hidden -PassThru
    $shell = New-Object -ComObject Shell.Application
    $changed = $false
    try {
        $wait = [Diagnostics.Stopwatch]::StartNew()
        $dockWindow = [IntPtr]::Zero
        while ($dockWindow -eq [IntPtr]::Zero -and $wait.ElapsedMilliseconds -lt 2000) {
            Start-Sleep -Milliseconds 80
            $dockWindow = [DockProbeNative]::FindDock($dockProcess.Id)
        }
        if ($dockWindow -eq [IntPtr]::Zero) { throw 'Attached dock window not found.' }
        Start-Sleep -Milliseconds 700
        if ($method -eq 'ToggleDesktop') { $shell.ToggleDesktop() } else { $shell.MinimizeAll() }
        $changed = $true
        Start-Sleep -Milliseconds 600
        $rect = New-Object DockProbeNative+Rect
        [void][DockProbeNative]::GetWindowRect($dockWindow, [ref]$rect)
        $result = [ordered]@{
            Command = $method
            Visible = [DockProbeNative]::IsWindowVisible($dockWindow)
            Minimized = [DockProbeNative]::IsIconic($dockWindow)
            HasDesktopParent = [DockProbeNative]::GetParent($dockWindow) -ne [IntPtr]::Zero
        }
        $point = New-Object DockProbeNative+Point
        $point.X = $rect.Left + 35
        $point.Y = $rect.Top + 18
        $result.HitTestReachesDock = [DockProbeNative]::WindowFromPoint($point) -eq $dockWindow
        $results += $result
        $bitmap = New-Object Drawing.Bitmap(($rect.Right-$rect.Left), ($rect.Bottom-$rect.Top))
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen($rect.Left,$rect.Top,0,0,$bitmap.Size)
            $bitmap.Save((Join-Path $OutputDirectory "$method-screen.png"),[Drawing.Imaging.ImageFormat]::Png)
            $colors = [Collections.Generic.HashSet[int]]::new()
            for ($pixelX = 0; $pixelX -lt $bitmap.Width; $pixelX += 3) {
                for ($pixelY = 0; $pixelY -lt $bitmap.Height; $pixelY += 3) {
                    [void]$colors.Add($bitmap.GetPixel($pixelX,$pixelY).ToArgb())
                }
            }
            $result.RenderedContent = $colors.Count -gt 30
        } finally { $graphics.Dispose(); $bitmap.Dispose() }
        $result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory "$method-check.json") -Encoding utf8
        if (-not $result.Visible -or $result.Minimized -or -not $result.HitTestReachesDock -or -not $result.RenderedContent) { throw "Dock failed $method : $($result | ConvertTo-Json -Compress)" }
    } finally {
        if ($changed) {
            if ($method -eq 'ToggleDesktop') { $shell.ToggleDesktop() } else { $shell.UndoMinimizeALL() }
        }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
        $normalWindow.Close()
        $normalWindow.Dispose()
        if (-not $dockProcess.WaitForExit(10000)) { $dockProcess.Kill(); $dockProcess.WaitForExit() }
        $dockProcess.Dispose()
    }
}
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputDirectory 'shell-checks.json') -Encoding utf8
$results | Format-Table
[void][DockProbeNative]::SetThreadDpiAwarenessContext($oldDpiContext)
