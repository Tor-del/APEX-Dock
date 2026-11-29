using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ApexDock;

internal static class WindowSorting
{
    public static List<DockEntry> Sort(IEnumerable<DockEntry> rows, string mode, List<nint> manualOrder)
    {
        return (mode switch
        {
            "title" => rows.OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase),
            "app" => rows.OrderBy(r => Path.GetFileNameWithoutExtension(r.Executable ?? ""), StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase),
            "newest" => rows.OrderByDescending(r => r.Window?.StartedAt ?? DateTimeOffset.MinValue),
            "oldest" => rows.OrderBy(r => r.Window?.StartedAt ?? DateTimeOffset.MaxValue),
            _ => rows.OrderBy(r => manualOrder.IndexOf(r.Window!.Handle))
        }).ToList();
    }
}
