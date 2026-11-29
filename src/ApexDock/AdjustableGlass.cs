using System;
using System.Runtime.InteropServices;

namespace ApexDock;

internal sealed class AdjustableGlass : IDisposable
{
    [DllImport("ApexGlass.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int GlassCreate(nint window, out nint instance);
    [DllImport("ApexGlass.dll", CallingConvention = CallingConvention.Cdecl)] private static extern int GlassUpdate(nint instance, int x, int y, int width, int height, float scale, float transparency, float amount, bool enabled, uint tint);
    [DllImport("ApexGlass.dll", CallingConvention = CallingConvention.Cdecl)] private static extern void GlassDestroy(nint instance);
    private nint instance;
    public bool Available => instance != 0;
    public AdjustableGlass(nint window)
    {
        try
        {
            int error = GlassCreate(window, out instance);
            if (error < 0) Log.Write($"Composition glass init failed: 0x{error:X8}");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { Log.Write(e.Message); }
    }
    public void Update(nint window, Settings settings)
    {
        if (instance == 0 || !Native.GetWindowRect(window, out var bounds)) return;
        int error = GlassUpdate(instance, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top,
            Native.GetDpiForWindow(window) / 96f, (float)Math.Clamp(settings.GlassTransparency / 100, 0, 1), (float)Math.Clamp(settings.BlurAmount, 0, 64), settings.GlassEnabled, (uint)(Appearance.Surface.R << 16 | Appearance.Surface.G << 8 | Appearance.Surface.B));
        if (error < 0) Log.Write($"Composition glass update failed: 0x{error:X8}");
    }
    public void Dispose() { if (instance != 0) { GlassDestroy(instance); instance = 0; } }
}
