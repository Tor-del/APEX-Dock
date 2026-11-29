using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ApexDock;

internal sealed class DesktopHost
{
    private readonly nint hwnd;
    public nint Parent { get; private set; }
    public bool AlwaysOnTop { get; set; }
    public bool Attached => Parent != 0 && Native.IsWindow(Parent) && Native.GetParent(hwnd) == Parent;

    public DesktopHost(nint hwnd) { this.hwnd = hwnd; }

    public bool Attach()
    {
        // Keep an independently composed top-level surface owned by the desktop.
        // Owned popups remain above their owner; HWND_BOTTOM keeps them below normal apps.
        nint host = 0;
        Native.EnumWindows((candidate, _) =>
        {
            var view = Native.FindWindowEx(candidate, 0, "SHELLDLL_DefView", null);
            if (view == 0) return true;
            host = candidate;
            return false;
        }, 0);
        if (host == 0) { Log.Write("Desktop icon host not found; standalone fallback."); return false; }
        Native.GetWindowRect(hwnd, out var bounds);
        var style = Native.GetWindowLong(hwnd, -16);
        var extended = Native.GetWindowLong(hwnd, -20);
        Native.SetWindowLong(hwnd, -16, (nint)((style.ToInt64() & ~0x40000000L) | 0x80000000L));
        Native.SetWindowLong(hwnd, -20, (nint)((extended.ToInt64() & ~0x40000L) | 0x80L | 0x08000000L));
        Marshal.SetLastPInvokeError(0);
        var old = Native.SetWindowLong(hwnd, -8, host); // GWLP_HWNDPARENT is owner for WS_POPUP.
        int error = Marshal.GetLastPInvokeError();
        if (old == 0 && error != 0)
        {
            Native.SetWindowLong(hwnd, -16, style);
            Native.SetWindowLong(hwnd, -20, extended);
            Log.Write("Desktop ownership failed: " + new Win32Exception(error).Message);
            return false;
        }
        Parent = host;
        Move(bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
        Log.Write($"Desktop attached. hwnd={hwnd:X}, parent={Parent:X}, DPI={Native.GetDpiForWindow(hwnd)}");
        return Attached;
    }

    public void Move(int screenX, int screenY, int width, int height, bool preserveZOrder = false)
    {
        var point = new Native.Point { X = screenX, Y = screenY };
        if (!AlwaysOnTop && (Native.GetWindowLong(hwnd, -20).ToInt64() & 8) != 0)
            Native.SetWindowPos(hwnd, -2, 0, 0, 0, 0, 0x13);
        Native.SetWindowPos(hwnd, AlwaysOnTop ? -1 : 1, point.X, point.Y, width, height, (uint)(0x10 | 0x20 | 0x40 | (preserveZOrder ? 0x4 : 0)));
    }
}
