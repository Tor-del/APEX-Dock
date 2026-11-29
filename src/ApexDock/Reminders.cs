using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ApexDock;

internal sealed class Reminder
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "timer";
    public string Label { get; set; } = "";
    public DateTimeOffset Due { get; set; }
    public bool Fired { get; set; }
    public TimeSpan? TimerDuration { get; set; }
    public bool RepeatSound { get; set; } = true;
    public void AssignDefaultName(DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(Label)) return;
        if (Kind == "alarm") { Label = Due.LocalDateTime.ToString("HH:mm", L.Culture); return; }
        var duration = TimerDuration ?? Due - now;
        int seconds = Math.Max(1, (int)Math.Round(duration.TotalSeconds));
        var parts = new List<string>();
        if (seconds >= 3600) parts.Add($"{seconds / 3600} " + L.T("ч", "h"));
        if (seconds % 3600 >= 60) parts.Add($"{seconds % 3600 / 60} " + L.T("мин", "min"));
        if (seconds % 60 > 0) parts.Add($"{seconds % 60} " + L.T("с", "s"));
        Label = L.T("Через ", "In ") + string.Join(" ", parts);
    }
    public void RearmTimer(TimeSpan duration, DateTimeOffset now, bool keepOriginal = false)
    {
        if (Kind != "timer" || duration <= TimeSpan.Zero || duration > TimeSpan.FromDays(365)) throw new ArgumentOutOfRangeException(nameof(duration));
        if (!keepOriginal || TimerDuration is null) TimerDuration = duration;
        Due = now + duration; Fired = false; PausedRemaining = null;
    }
    public TimeSpan? PausedRemaining { get; set; }
    public int RepeatDays { get; set; }
    public int? AlarmHour { get; set; }
    public int? AlarmMinute { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool Paused => Kind == "timer" && PausedRemaining.HasValue;
    [System.Text.Json.Serialization.JsonIgnore] public string Name => string.IsNullOrWhiteSpace(Label) ? Kind == "timer" ? L.T("Таймер", "Timer") : L.T("Будильник", "Alarm") : Label;
    public string Status(DateTimeOffset now) => Fired ? L.T("Время вышло", "Time is up") : Paused ? L.T("Пауза · ", "Paused · ") + Remaining(PausedRemaining!.Value) : Kind == "alarm" ? Due.LocalDateTime.ToString("g", L.Culture) + "\n" + Countdown(now) : Remaining(Due - now);
    public string Countdown(DateTimeOffset now) => L.T("Через ", "In ") + Remaining(Due - now);
    public bool Pause(DateTimeOffset now)
    {
        if (Kind != "timer" || Fired || Paused || Due <= now) return false;
        PausedRemaining = Due - now; return true;
    }
    public bool Resume(DateTimeOffset now)
    {
        if (!Paused || Fired) return false;
        Due = now + PausedRemaining!.Value; PausedRemaining = null; return true;
    }
    public void SetRepeatDays(int days, DateTimeOffset now)
    {
        if (Kind != "alarm") return;
        AlarmHour ??= Due.LocalDateTime.Hour; AlarmMinute ??= Due.LocalDateTime.Minute;
        RepeatDays = days & 127; Fired = false;
        Due = ReminderParser.NextAlarm(AlarmHour.Value, AlarmMinute.Value, RepeatDays, now);
    }
    [System.Text.Json.Serialization.JsonIgnore] public string RepeatDescription => RepeatDays == 0 ? L.T("Однократно", "One time") : string.Join(" · ", Enumerable.Range(0, 7).Select(i => (DayOfWeek)((i + 1) % 7)).Where(day => (RepeatDays & (1 << (int)day)) != 0).Select(DayName));
    public static string DayName(DayOfWeek day) => L.Culture.DateTimeFormat.AbbreviatedDayNames[(int)day];
    internal static string Remaining(TimeSpan value) => value <= TimeSpan.Zero ? "00:00:00" : value.TotalDays >= 1 ? $"{(int)value.TotalDays}{L.T("д", "d")} {value.Hours:00}:{value.Minutes:00}:{value.Seconds:00}" : $"{value.Hours:00}:{value.Minutes:00}:{value.Seconds:00}";
}

internal static class ReminderParser
{
    public static bool TryParse(string text, DateTimeOffset now, out Reminder? reminder)
    {
        return ReminderCommands.TryParse(text, now, out reminder);
    }
    public static bool TryAlarm(int hour, int minute, DateTimeOffset now, out Reminder? reminder)
    {
        reminder = null;
        if (hour is < 0 or > 23 || minute is < 0 or > 59) return false;
        reminder = new Reminder { Kind = "alarm", AlarmHour = hour, AlarmMinute = minute, Due = NextAlarm(hour, minute, 0, now) }; return true;
    }
    public static DateTimeOffset NextAlarm(int hour, int minute, int days, DateTimeOffset after)
    {
        if (hour is < 0 or > 23 || minute is < 0 or > 59) throw new ArgumentOutOfRangeException(nameof(hour));
        for (int offset = 0; offset <= 14; offset++)
        {
            var local = DateTime.SpecifyKind(after.LocalDateTime.Date.AddDays(offset).AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
            if (days != 0 && (days & (1 << (int)local.DayOfWeek)) == 0 || TimeZoneInfo.Local.IsInvalidTime(local)) continue;
            var candidate = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
            if (candidate > after) return candidate;
        }
        throw new InvalidOperationException("No valid alarm occurrence found.");
    }
    public static List<Reminder> TakeDue(IEnumerable<Reminder> reminders, DateTimeOffset now)
    {
        var due = reminders.Where(r => !r.Fired && !r.Paused && r.Due <= now).ToList();
        var alerts = new List<Reminder>();
        foreach (var reminder in due)
        {
            alerts.Add(new Reminder { Id = reminder.Id, Kind = reminder.Kind, Label = reminder.Label, Due = reminder.Due, TimerDuration = reminder.TimerDuration, RepeatSound = reminder.RepeatSound });
            if (reminder.Kind == "alarm" && reminder.RepeatDays != 0) reminder.SetRepeatDays(reminder.RepeatDays, now);
            else reminder.Fired = true;
        }
        return alerts;
    }
}
