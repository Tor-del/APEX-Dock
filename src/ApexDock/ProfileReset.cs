using System;
using System.IO;

namespace ApexDock;

internal static class ProfileReset
{
    public static void DeleteData(string directory)
    {
        string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (!string.Equals(target, Path.TrimEndingDirectorySeparator(Path.GetFullPath(Log.DirectoryPath)), StringComparison.OrdinalIgnoreCase) || Directory.GetParent(target) is null || target.Equals(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.OrdinalIgnoreCase) || target.Equals(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid application data directory.");
        if (Directory.Exists(target)) Remove(new DirectoryInfo(target));
    }
    private static void Remove(DirectoryInfo folder)
    {
        if ((folder.Attributes & FileAttributes.ReparsePoint) != 0) { folder.Delete(); return; }
        foreach (var file in folder.GetFiles())
        {
            if ((file.Attributes & FileAttributes.ReparsePoint) == 0) file.Attributes &= ~FileAttributes.ReadOnly;
            file.Delete();
        }
        foreach (var child in folder.GetDirectories()) Remove(child);
        folder.Delete();
    }
}
