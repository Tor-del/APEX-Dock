using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace ApexDock;

internal static class ShellLinks
{
    public static bool Open(Window owner, Uri address)
    {
        try { Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true }); return true; }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        { new NoticeWindow(L.T("Не удалось открыть ссылку", "Unable to open link"), error.Message) { Owner = owner }.ShowDialog(); return false; }
    }
}
