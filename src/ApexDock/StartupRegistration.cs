using System;
using Microsoft.Win32;

namespace ApexDock;

internal sealed class StartupRegistration
{
    internal const string DefaultKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string keyPath;
    private readonly string valueName;
    public StartupRegistration(string keyPath = DefaultKey, string valueName = "ApexDock") { this.keyPath = keyPath; this.valueName = valueName; }
    public bool Enabled
    {
        get
        {
            try { using var key = Registry.CurrentUser.OpenSubKey(keyPath); return key?.GetValue(valueName) is string text && !string.IsNullOrWhiteSpace(text); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException) { Log.Write(e.Message); return false; }
        }
    }
    public void SetEnabled(bool enabled, string? executable = null)
    {
        if (enabled)
        {
            string path = executable ?? Environment.ProcessPath ?? throw new InvalidOperationException(L.T("Не удалось определить путь приложения."));
            using var key = Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue(valueName, CommandLine.Quote(path), RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, true);
            key?.DeleteValue(valueName, false);
        }
    }
}
