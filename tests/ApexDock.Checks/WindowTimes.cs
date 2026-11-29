using System;
using System.Text.Json;
using ApexDock;

internal static partial class Program
{
    private static void CheckWindowTimeSources()
    {
        var now = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
        var window = new WindowEntry(123, "Document", "editor.exe", now.AddMinutes(-2), true)
        { ProcessStartedAt = now.AddHours(-3), WindowObservedAt = now.AddMinutes(-1) };
        Check(WindowAge.Format(window, now, source: "window") == "00:02:00", "window age is independent of its older process");
        Check(WindowAge.Format(window, now, source: "process") == "03:00:00", "process age remains available when exact window creation is known");
        var otherWindow = window with { Handle = 124, StartedAt = now.AddSeconds(-30) };
        Check(WindowAge.Format(otherWindow, now, source: "window") == "00:00:30", "windows of the same process have independent ages");
        var preExisting = window with { StartedAt = window.ProcessStartedAt, ExactWindowTime = false };
        Check(WindowAge.Format(preExisting, now, source: "window") == "≥00:01:00", "pre-existing windows display only the known lower bound");
        Check(WindowAge.Format(preExisting, now, ignoreSeconds: true, source: "window") == "≥00:01", "minute-only mode preserves the lower-bound marker");
        Check(WindowAge.Format(preExisting, now) == "03:00:00", "automatic mode preserves the previous process fallback");
        Check(WindowAge.Format(window with { ProcessStartedAt = null }, now, source: "process") == "—", "unknown process time never falls back to window time");
        Check(WindowAge.Format(new WindowEntry(125, "Unknown", null), now, source: "window") == "—", "missing observation time is not invented");
        Check(WindowAge.Format(window, now.AddHours(-4), source: "window") == "00:00:00", "clock changes cannot produce negative window ages");
        var settings = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(new Settings { ShowProcessName = false, WindowAgeSource = "window" }))!;
        Check(!settings.ShowProcessName && settings.WindowAgeSource == "window", "process name and time source preferences survive restart");
        var defaults = JsonSerializer.Deserialize<Settings>("{}")!;
        Check(defaults.ShowProcessName && defaults.WindowAgeSource == "auto", "older settings preserve process names and original age behavior");
    }
}
