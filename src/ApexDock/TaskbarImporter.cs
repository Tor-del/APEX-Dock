using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace ApexDock;

internal sealed record TaskbarShortcut(string Name, string Path);
internal sealed record ImportResult(int Added, int Skipped, IReadOnlyList<string> Errors);
internal static class TaskbarImporter
{
    public static string SourceDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
    public static IReadOnlyList<TaskbarShortcut> Discover(string? directory = null)
    {
        directory ??= SourceDirectory;
        if (!Directory.Exists(directory)) return Array.Empty<TaskbarShortcut>();
        return Directory.EnumerateFiles(directory, "*.lnk").OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
            .Select(path => new TaskbarShortcut(Path.GetFileNameWithoutExtension(path), path)).ToList();
    }
    public static ImportResult Import(Settings settings, IEnumerable<TaskbarShortcut> selected, string? destination = null)
    {
        destination ??= Path.Combine(Log.DirectoryPath, "Shortcuts");
        int added = 0, skipped = 0;
        var errors = new List<string>();
        Directory.CreateDirectory(destination);
        foreach (var item in selected)
        {
            try
            {
                var candidate = LaunchService.CreatePin(item.Path);
                string fingerprint = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(item.Path)))[..24];
                string copy = Path.Combine(destination, fingerprint + ".lnk");
                bool duplicate = settings.Pins.Any(pin => string.Equals(pin.LaunchPath, item.Path, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(pin.LaunchPath, copy, StringComparison.OrdinalIgnoreCase)
                    || (DockModel.SameExecutable(pin.Executable, candidate.Executable) && pin.Arguments.Trim() == candidate.Arguments.Trim()));
                if (duplicate) { skipped++; continue; }
                if (!File.Exists(copy)) File.Copy(item.Path, copy);
                settings.Pins.Add(LaunchService.CreatePin(copy) with { Name = item.Name });
                added++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException)
            { errors.Add(item.Name + ": " + e.Message); }
        }
        return new ImportResult(added, skipped, errors);
    }
}
