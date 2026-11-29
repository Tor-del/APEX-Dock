using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Threading;

namespace ApexDock;

internal sealed class WindowsService : IDisposable
{
    private readonly Native.WinEventProc callback;
    private readonly List<nint> hooks = new();
    private readonly DispatcherTimer debounce;
    private readonly Dictionary<nint, long> order = new();
    private long sequence;
    private readonly Dictionary<nint, DateTimeOffset> created = new();
    private readonly Dictionary<nint, DateTimeOffset> observed = new();
    public event Action? Changed;
    public nint LastForeground { get; private set; }

    public WindowsService(Dispatcher dispatcher)
    {
        debounce = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(120) };
        debounce.Tick += (_, _) => { debounce.Stop(); Changed?.Invoke(); };
        callback = (_, evt, hwnd, obj, child, _, eventTime) =>
        {
            if (evt == 3) LastForeground = hwnd;
            if (evt != 3 && (obj != 0 || child != 0)) return;
            Native.GetWindowThreadProcessId(hwnd, out uint eventProcess);
            if (eventProcess == Environment.ProcessId) return;
            if (evt == 0x8000 && (Native.GetWindowLong(hwnd, -16).ToInt64() & 0x40000000L) == 0)
            {
                observed.Remove(hwnd);
                created[hwnd] = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - eventTime));
            }
            if (evt == 0x8001) { created.Remove(hwnd); observed.Remove(hwnd); }
            dispatcher.BeginInvoke(() => { debounce.Stop(); debounce.Start(); });
        };
        hooks.Add(Native.SetWinEventHook(3, 3, 0, callback, 0, 0, 0));
        hooks.Add(Native.SetWinEventHook(0x16, 0x17, 0, callback, 0, 0, 0));
        hooks.Add(Native.SetWinEventHook(0x8000, 0x8003, 0, callback, 0, 0, 0));
        hooks.Add(Native.SetWinEventHook(0x800C, 0x800C, 0, callback, 0, 0, 0));
        LastForeground = Native.GetForegroundWindow();
    }

    public List<WindowEntry> Enumerate()
    {
        var result = new List<WindowEntry>();
        var processes = new Dictionary<uint, (string? Path, DateTimeOffset? Started)>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd)) return true;
            long style = Native.GetWindowLong(hwnd, -20).ToInt64();
            if ((style & 0x80) != 0 || (style & 0x08000000) != 0) return true; // tool/no-activate
            if (Native.GetWindow(hwnd, 4) != 0 && (style & 0x40000) == 0) return true;
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == Environment.ProcessId) return true;
            var title = new StringBuilder(1024);
            Native.GetWindowText(hwnd, title, title.Capacity);
            if (title.Length == 0) return true;
            var cls = new StringBuilder(256);
            Native.GetClassName(hwnd, cls, cls.Capacity);
            if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            if (Native.DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            if (!order.ContainsKey(hwnd)) order[hwnd] = sequence++;
            if (!processes.TryGetValue(pid, out var info)) { info = GetProcessInfo(pid); processes[pid] = info; }
            bool exact = created.TryGetValue(hwnd, out var opened);
            if (!observed.TryGetValue(hwnd, out var firstSeen)) observed[hwnd] = firstSeen = DateTimeOffset.UtcNow;
            result.Add(new WindowEntry(hwnd, title.ToString(), info.Path, exact ? opened : info.Started, exact)
            { ProcessStartedAt = info.Started, WindowObservedAt = firstSeen });
            return true;
        }, 0);
        result.Sort((a, b) => order[a.Handle].CompareTo(order[b.Handle]));
        var live = new HashSet<nint>(result.ConvertAll(w => w.Handle));
        foreach (var key in new List<nint>(order.Keys)) if (!live.Contains(key)) order.Remove(key);
        foreach (var key in new List<nint>(observed.Keys)) if (!Native.IsWindow(key)) observed.Remove(key);
        foreach (var key in new List<nint>(created.Keys)) if (!Native.IsWindow(key)) created.Remove(key);
        return result;
    }

    private static (string? Path, DateTimeOffset? Started) GetProcessInfo(uint pid)
    {
        nint process = Native.OpenProcess(0x1000, false, pid);
        if (process == 0) return (null, null);
        try
        {
            var text = new StringBuilder(32768); int size = text.Capacity;
            string? path = Native.QueryFullProcessImageName(process, 0, text, ref size) ? text.ToString() : null;
            DateTimeOffset? started = Native.GetProcessTimes(process, out long creation, out _, out _, out _) ? DateTimeOffset.FromFileTime(creation).ToUniversalTime() : null;
            return (path, started);
        }
        finally { Native.CloseHandle(process); }
    }

    public static void Activate(nint hwnd)
    {
        if (!Native.IsWindow(hwnd)) return;
        if (Native.IsIconic(hwnd)) Native.ShowWindowAsync(hwnd, 9);
        if (!Native.SetForegroundWindow(hwnd)) Log.Write($"Foreground request declined: {hwnd:X}");
    }

    public void Toggle(nint hwnd, nint? foregroundAtPress = null)
    {
        // WPF/Explorer can change focus during mouse-down. Use the state before that transition.
        if ((foregroundAtPress ?? Native.GetForegroundWindow()) == hwnd && !Native.IsIconic(hwnd)) Native.ShowWindowAsync(hwnd, 6);
        else Activate(hwnd);
    }

    public void Dispose()
    {
        debounce.Stop();
        foreach (var hook in hooks) if (hook != 0) Native.UnhookWinEvent(hook);
        GC.KeepAlive(callback);
    }
}
