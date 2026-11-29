using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace ApexDock;

internal sealed class Settings
{
    public int X { get; set; } = 32;
    public int Y { get; set; } = 140;
    public bool ShowWindowTitles { get; set; } = true;
    public bool GlassEnabled { get; set; } = true;
    public bool ShowClock { get; set; } = false;
    public bool AlwaysOnTop { get; set; } = true;
    public bool ShowWindowAge { get; set; } = true;
    public bool ShowProcessName { get; set; } = true;
    public string WindowAgeSource { get; set; } = "auto";
    public bool IgnoreWindowAgeSeconds { get; set; }
    public bool ShowClockSeconds { get; set; }
    public string HeightMode { get; set; } = "auto";
    public double FixedPanelHeight { get; set; } = 700;
    public double PanelHeightPercent { get; set; } = 80;
    public List<string> SectionOrder { get; set; } = new() { "pinned", "windows", "clock", "reminders" };
    public bool StartFromBottom { get; set; }
    public bool FlexibleSpacer { get; set; }
    public bool ReserveScreenEdge { get; set; }
    public string? SkippedReleaseTag { get; set; }
    public bool ShowCloseButtons { get; set; } = false;
    public string Theme { get; set; } = "system";
    public bool UseSystemAccent { get; set; } = true;
    public string AccentColor { get; set; } = "#7ED0FF";
    public string WindowSort { get; set; } = "manual";
    public List<Reminder> Reminders { get; set; } = new();
    public string TimerSound { get; set; } = "system";
    public string AlarmSound { get; set; } = "system";
    public double TimerVolume { get; set; } = 70;
    public double AlarmVolume { get; set; } = 70;
    [System.Text.Json.Serialization.JsonIgnore] public bool FirstRun { get; private set; }
    public double GlassTransparency { get; set; } = 65;
    public double BlurAmount { get; set; } = 18;
    public double ClockFontSize { get; set; } = 24;
    public double DateFontSize { get; set; } = 11;
    public double IconSize { get; set; } = 34;
    public double PanelWidth { get; set; } = 300;
    public double CompactPanelWidth { get; set; } = 84;
    public List<Pin> Pins { get; set; } = new();
    private static string FilePath => Path.Combine(Log.DirectoryPath, "settings.json");
    public static Settings Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new() { FirstRun = true } : new() { FirstRun = true }; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write(e.Message); return new(); }
    }
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.DirectoryPath);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e.Message); }
    }
}
