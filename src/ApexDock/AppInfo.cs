using System;
using System.Reflection;

namespace ApexDock;

internal static class AppInfo
{
    public const string Repository = "https://github.com/Tor-del/APEX-Dock";
    public const string Author = "Tor-del";
    public static Version Version { get; } = new(typeof(AppInfo).Assembly.GetName().Version!.ToString(3));
    public static string InstallerName(Version version) => $"ApexDock-Setup-{version.ToString(3)}-x64.exe";
}
