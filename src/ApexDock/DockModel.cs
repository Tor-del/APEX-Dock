using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ApexDock;

public sealed record Pin(string Id, string Name, string LaunchPath, string? Executable, string Arguments = "", string WorkingDirectory = "");
public sealed record WindowEntry(nint Handle, string Title, string? Executable, DateTimeOffset? StartedAt = null, bool ExactWindowTime = false)
{
    public DateTimeOffset? ProcessStartedAt { get; init; }
    public DateTimeOffset? WindowObservedAt { get; init; }
}
public sealed record DockEntry(Pin? Pin, WindowEntry? Window)
{
    public string Key => Pin is not null ? "pin:" + Pin.Id : "window:" + Window!.Handle;
    public string Title => Window?.Title ?? Pin!.Name;
    public string? Executable => Pin?.Executable ?? Window?.Executable;
}

public static class DockModel
{
    public static bool SameExecutable(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    // Existing substitutions survive enumeration/Z-order changes. A window occupies exactly one slot.
    public static List<DockEntry> Compose(IReadOnlyList<Pin> pins, IReadOnlyList<WindowEntry> windows,
        IReadOnlyDictionary<string, nint> previous, IReadOnlySet<nint>? explicitlyUnpinned = null)
    {
        var available = windows.ToDictionary(w => w.Handle);
        var result = new List<DockEntry>();
        foreach (var pin in pins)
        {
            WindowEntry? match = null;
            if (previous.TryGetValue(pin.Id, out var handle) && available.TryGetValue(handle, out var old)
                && explicitlyUnpinned?.Contains(handle) != true && SameExecutable(pin.Executable, old.Executable)) match = old;
            match ??= windows.FirstOrDefault(w => available.ContainsKey(w.Handle) && explicitlyUnpinned?.Contains(w.Handle) != true && SameExecutable(pin.Executable, w.Executable));
            if (match is not null) available.Remove(match.Handle);
            result.Add(new DockEntry(pin, match));
        }
        result.AddRange(windows.Where(w => available.ContainsKey(w.Handle)).Select(w => new DockEntry(null, w)));
        return result;
    }
}
