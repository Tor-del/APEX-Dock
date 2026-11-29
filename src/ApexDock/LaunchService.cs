using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexDock;

public static class CommandLine
{
    // CommandLineToArgvW / C-runtime compatible quoting, including trailing backslashes.
    public static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        int slashes = 0;
        foreach (char c in value)
        {
            if (c == '\\') { slashes++; continue; }
            if (c == '"') { result.Append('\\', slashes * 2 + 1); result.Append('"'); }
            else { result.Append('\\', slashes); result.Append(c); }
            slashes = 0;
        }
        result.Append('\\', slashes * 2).Append('"');
        return result.ToString();
    }
}

internal static class LaunchService
{
    public static Pin CreatePin(string path)
    {
        if (TryLink(path, out var link)) return new Pin(Guid.NewGuid().ToString("N"), string.IsNullOrEmpty(link!.Host) ? link.Scheme : link.Host, link.AbsoluteUri, null);
        path = Path.GetFullPath(path);
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is not (".exe" or ".lnk" or ".url")) throw new ArgumentException(L.T("Добавьте EXE, LNK или URL-ярлык."));
        string name = Path.GetFileNameWithoutExtension(path);
        if (extension == ".exe") return new Pin(Guid.NewGuid().ToString("N"), name, path, path);
        if (extension == ".url") return new Pin(Guid.NewGuid().ToString("N"), name, path, null);
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(path);
            string target = Environment.ExpandEnvironmentVariables((string)((dynamic)shortcut).TargetPath);
            string args = (string)((dynamic)shortcut).Arguments;
            string directory = Environment.ExpandEnvironmentVariables((string)((dynamic)shortcut).WorkingDirectory);
            string? exe = Path.IsPathFullyQualified(target) && Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target) ? Path.GetFullPath(target) : null;
            return new Pin(Guid.NewGuid().ToString("N"), name, path, exe, args, directory);
        }
        finally
        {
            if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
        }
    }
    public static bool TryLink(string value, out Uri? link)
    {
        link = null;
        return !Path.IsPathFullyQualified(value) && Uri.TryCreate(value, UriKind.Absolute, out link) && !link.IsFile && link.Scheme is not ("javascript" or "data" or "vbscript");
    }

    public static void Launch(DockEntry entry, IReadOnlyList<string>? files = null)
    {
        string target = entry.Pin?.LaunchPath ?? entry.Executable ?? throw new InvalidOperationException(L.T("Не удалось определить EXE этого окна."));
        var start = new ProcessStartInfo(target) { UseShellExecute = true };
        if (files is { Count: > 0 })
        {
            start.FileName = entry.Executable ?? throw new InvalidOperationException(L.T("Для передачи файла нужен ярлык с однозначным EXE."));
            string original = entry.Pin?.Arguments ?? "";
            start.Arguments = string.Join(" ", new[] { original }.Where(s => s.Length > 0).Concat(files.Select(CommandLine.Quote)));
            if (!string.IsNullOrEmpty(entry.Pin?.WorkingDirectory)) start.WorkingDirectory = entry.Pin.WorkingDirectory;
        }
        Process.Start(start)?.Dispose();
    }

    private static readonly Dictionary<string, ImageSource?> icons = new(StringComparer.OrdinalIgnoreCase);
    public static ImageSource? Icon(string? path)
    {
        if (path is null) return null;
        if (icons.TryGetValue(path, out var cached)) return cached;
        ImageSource? image = null;
        nint extracted = 0, small = 0;
        try
        {
            if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)
                && Native.SHDefExtractIcon(path, 0, 0, out extracted, out small, 128) == 0 && extracted != 0)
            {
                image = Imaging.CreateBitmapSourceFromHIcon(extracted, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); image.Freeze();
            }
        }
        finally { if (extracted != 0) Native.DestroyIcon(extracted); if (small != 0) Native.DestroyIcon(small); }
        if (image is null && Native.SHGetFileInfo(path, 0, out var info, (uint)Marshal.SizeOf<Native.ShellFileInfo>(), 0x100) != 0 && info.Icon != 0)
        {
            try { image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(40, 40)); image.Freeze(); }
            finally { Native.DestroyIcon(info.Icon); }
        }
        // Bounded cache: dynamic executable paths must not grow memory indefinitely.
        if (icons.Count >= 256) icons.Clear();
        icons[path] = image;
        return image;
    }
}
