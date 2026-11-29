using System;
using System.ComponentModel;
using System.Diagnostics;

namespace ApexDock;

internal sealed record WindowTarget(nint Window, uint ProcessId, DateTime? ProcessStarted, string ProcessName);

internal static class WindowActions
{
    internal const int Restore = 0xF120, Minimize = 0xF020, Maximize = 0xF030, Close = 0xF060;

    public static WindowTarget Capture(nint window)
    {
        if (!Native.IsWindow(window)) throw new InvalidOperationException(L.T("Это окно уже закрыто."));
        Native.GetWindowThreadProcessId(window, out uint pid);
        DateTime? started = null; string name = L.T("Процесс ") + pid;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            name = process.ProcessName;
            started = process.StartTime.ToUniversalTime();
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or ArgumentException) { }
        return new WindowTarget(window, pid, started, name);
    }

    private static void Validate(WindowTarget target)
    {
        Native.GetWindowThreadProcessId(target.Window, out uint pid);
        if (!Native.IsWindow(target.Window) || pid != target.ProcessId) throw new InvalidOperationException(L.T("Окно уже закрыто или изменилось. Откройте меню заново."));
    }

    public static void Send(WindowTarget target, int command)
    {
        Validate(target);
        if (command is not (Restore or Minimize or Maximize or Close)) throw new ArgumentOutOfRangeException(nameof(command));
        if (!Native.PostMessage(target.Window, 0x112, command, 0)) throw new Win32Exception();
    }

    public static void Activate(WindowTarget target)
    {
        Validate(target);
        WindowsService.Activate(target.Window);
    }

    public static void Terminate(WindowTarget target)
    {
        Validate(target);
        if (target.ProcessId == Environment.ProcessId || target.ProcessStarted is null) throw new InvalidOperationException(L.T("Невозможно безопасно определить процесс для завершения."));
        using var process = Process.GetProcessById((int)target.ProcessId);
        if (process.StartTime.ToUniversalTime() != target.ProcessStarted) throw new InvalidOperationException(L.T("Процесс уже изменился. Откройте меню заново."));
        process.Kill(entireProcessTree: false);
    }
}
