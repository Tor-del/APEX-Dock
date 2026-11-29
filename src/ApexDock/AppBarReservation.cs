using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace ApexDock;

internal sealed class AppBarReservation : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] private struct Data { public uint Size; public nint Window; public uint Callback, Edge; public Native.Rect Rect; public nint Parameter; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorData { public uint Size; public Native.Rect Monitor, Work; public uint Flags; }
    [DllImport("shell32.dll")] private static extern nuint SHAppBarMessage(uint message, ref Data data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string message);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Native.Point point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(nint monitor, ref MonitorData data);
    private HwndSource? proxy;
    private readonly Action changed;
    private readonly uint callback = RegisterWindowMessage("ApexDock.AppBarCallback");
    private readonly uint explorerRestart = RegisterWindowMessage("TaskbarCreated");
    private bool registered, updating;
    private string? monitorName;
    private uint edge;
    public Rectangle? Reserved { get; private set; }
    public AppBarReservation(Action changed) => this.changed = changed;
    public static Rectangle WorkArea(Forms.Screen screen)
    {
        var bounds = screen.Bounds; var monitor = MonitorFromPoint(new Native.Point { X = bounds.Left + bounds.Width / 2, Y = bounds.Top + bounds.Height / 2 }, 2);
        var data = new MonitorData { Size = (uint)Marshal.SizeOf<MonitorData>() };
        return GetMonitorInfo(monitor, ref data) ? Rectangle.FromLTRB(data.Work.Left, data.Work.Top, data.Work.Right, data.Work.Bottom) : screen.WorkingArea;
    }
    public Rectangle BaseArea(Forms.Screen screen)
    {
        var work = WorkArea(screen);
        return monitorName == screen.DeviceName && Reserved is { } strip ? Rectangle.Union(work, strip) : work;
    }
    public Rectangle? Update(Forms.Screen screen, int width, int x, bool enabled)
    {
        var area = BaseArea(screen);
        uint? wanted = Math.Abs(x - area.Left) <= 16 ? 0u : Math.Abs(x + width - area.Right) <= 16 ? 2u : null;
        if (!enabled || wanted is null) { Release(); return null; }
        if (proxy is null)
        {
            proxy = new HwndSource(new HwndSourceParameters("APEX Dock reserved edge") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x080000A0, UsesPerPixelOpacity = true, Width = 1, Height = 1 });
            proxy.AddHook(Message);
        }
        var data = new Data { Size = (uint)Marshal.SizeOf<Data>(), Window = proxy.Handle, Callback = callback, Edge = wanted.Value };
        updating = true;
        try
        {
            if (!registered) { if (SHAppBarMessage(0, ref data) == 0) return null; registered = true; }
            var bounds = screen.Bounds; data.Rect = new Native.Rect { Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom };
            SHAppBarMessage(2, ref data);
            if (wanted == 0) data.Rect.Right = data.Rect.Left + width; else data.Rect.Left = data.Rect.Right - width;
            var rectangle = Rectangle.FromLTRB(data.Rect.Left, data.Rect.Top, data.Rect.Right, data.Rect.Bottom);
            if (Reserved != rectangle || edge != wanted || monitorName != screen.DeviceName)
            {
                SHAppBarMessage(3, ref data);
                rectangle = Rectangle.FromLTRB(data.Rect.Left, data.Rect.Top, data.Rect.Right, data.Rect.Bottom);
                Reserved = rectangle; edge = wanted.Value; monitorName = screen.DeviceName;
                Native.SetWindowPos(proxy.Handle, 0, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, 0x54);
                SHAppBarMessage(9, ref data);
            }
            return rectangle;
        }
        finally { updating = false; }
    }
    private nint Message(nint window, int message, nint wp, nint lp, ref bool handled)
    {
        if (message == 0x84) { handled = true; return -1; }
        if (message == 0x21) { handled = true; return 3; }
        if ((uint)message == explorerRestart) { registered = false; Reserved = null; changed(); }
        else if ((uint)message == callback && wp == 1 && !updating && registered) changed();
        return 0;
    }
    public void Release()
    {
        bool wasRegistered = registered; registered = false; Reserved = null; monitorName = null;
        if (wasRegistered && proxy is not null) { var data = new Data { Size = (uint)Marshal.SizeOf<Data>(), Window = proxy.Handle }; SHAppBarMessage(1, ref data); }
    }
    public void Dispose() { Release(); proxy?.Dispose(); proxy = null; }
}
