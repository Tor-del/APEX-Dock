using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace ApexDock;

// Explorer can activate the desktop before WM_MOUSEACTIVATE reaches its child.
// Observe only mouse-downs on this dock, before Windows posts them; never consume input.
internal sealed class DockClickTracker : IDisposable
{
    private sealed record Press(nint Foreground, long Time);
    private readonly Native.MouseHookProc callback;
    private readonly Thread thread;
    private readonly ManualResetEventSlim ready = new();
    private Dispatcher? dispatcher;
    private Press? press;
    private nint hook;

    public DockClickTracker(nint dockWindow)
    {
        callback = (code, message, data) =>
        {
            if (code >= 0 && message == 0x201)
            {
                var mouse = Marshal.PtrToStructure<Native.MouseHookData>(data);
                nint hit = Native.WindowFromPoint(mouse.Position);
                Volatile.Write(ref press, hit == dockWindow || Native.IsChild(dockWindow, hit)
                    ? new Press(Native.GetForegroundWindow(), Environment.TickCount64) : null);
            }
            return Native.CallNextHookEx(hook, code, message, data);
        };
        thread = new Thread(() =>
        {
            Native.SetThreadDpiAwarenessContext(-4);
            dispatcher = Dispatcher.CurrentDispatcher;
            hook = Native.SetWindowsHookEx(14, callback, Native.GetModuleHandle(null), 0);
            ready.Set();
            if (hook != 0) Dispatcher.Run();
            if (hook != 0) Native.UnhookWindowsHookEx(hook);
        }) { IsBackground = true, Name = "APEX Dock click observer" };
        thread.Start();
        ready.Wait();
        if (hook == 0) Log.Write("Click observer unavailable; using window-message focus snapshot.");
    }

    public nint? TakeForeground()
    {
        var captured = Interlocked.Exchange(ref press, null);
        return captured is not null && Environment.TickCount64 - captured.Time < 2000 ? captured.Foreground : null;
    }

    public void Dispose()
    {
        if (dispatcher is not null && !dispatcher.HasShutdownStarted) dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
        thread.Join(500);
        ready.Dispose();
        GC.KeepAlive(callback);
    }
}
