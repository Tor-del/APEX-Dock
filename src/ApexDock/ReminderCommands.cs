using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ApexDock;

// One grammar validates partial edits and parses complete commands. No ignored text.
internal static class ReminderCommands
{
    private sealed record Head(string[] Words, bool Alarm, bool Russian);
    private static readonly Head[] Heads = BuildHeads();
    private static readonly (string Word, double Factor)[] RuUnits = Units("час часа часов ч", 3600).Concat(Units("минута минуту минуты минут мин", 60)).Concat(Units("секунда секунду секунды секунд сек", 1)).ToArray();
    private static readonly (string Word, double Factor)[] EnUnits = Units("hour hours hr hrs h", 3600).Concat(Units("minute minutes min mins m", 60)).Concat(Units("second seconds sec secs s", 1)).ToArray();
    private static (string, double)[] Units(string words, double factor) => words.Split(' ').Select(word => (word, factor)).ToArray();
    private static Head[] BuildHeads()
    {
        var result = new System.Collections.Generic.List<Head>();
        foreach (bool alarm in new[] { false, true }) foreach (bool ru in new[] { true, false })
        {
            string noun = ru ? alarm ? "будильник" : "таймер" : alarm ? "alarm" : "timer";
            var prefixes = ru ? new[] { "", "установи ", "поставь " } : new[] { "", "set ", alarm ? "set an " : "set a " };
            foreach (string prefix in prefixes) foreach (string prep in ru && !alarm ? new[] { "", " на", " через" } : new[] { "", ru ? " на" : alarm ? " at" : " for" })
                result.Add(new Head((prefix + noun + prep).Split(' '), alarm, ru));
        }
        return result.ToArray();
    }
    public static bool IsAllowedPrefix(string text) => Analyze(text, true, DateTimeOffset.Now, out _);
    public static bool TryParse(string text, DateTimeOffset now, out Reminder? reminder) => Analyze(text, false, now, out reminder);
    private static bool Analyze(string text, bool prefix, DateTimeOffset now, out Reminder? reminder)
    {
        reminder = null;
        if (text.Length > 160 || text.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or ':' or '.' or ','))) return false;
        var words = text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return prefix;
        bool open = !text.EndsWith(' ');
        foreach (var normalized in WordNumbers.Expand(words, prefix && open, prefix))
            if (AnalyzeTokens(normalized, open, prefix, now, out reminder)) return true;
        return false;
    }
    private static bool AnalyzeTokens(string[] words, bool open, bool prefix, DateTimeOffset now, out Reminder? reminder)
    {
        reminder = null;
        foreach (var head in Heads)
        {
            bool mismatch = false;
            for (int i = 0; i < head.Words.Length; i++)
            {
                if (i == words.Length) { if (prefix) return true; mismatch = true; break; }
                if (words[i] == head.Words[i]) continue;
                if (prefix && open && i == words.Length - 1 && head.Words[i].StartsWith(words[i], StringComparison.Ordinal)) return true;
                mismatch = true; break;
            }
            if (mismatch) continue;
            int start = head.Words.Length;
            if (head.Alarm)
            {
                if (ReadAlarm(words, start, open, prefix, head.Russian, out int hour, out int minute))
                {
                    if (prefix) return true;
                    return ReminderParser.TryAlarm(hour, minute, now, out reminder);
                }
            }
            else if (ReadTimer(words, start, open, prefix, head.Russian, 0, 3601, out double seconds))
            {
                if (!prefix) reminder = new Reminder { Due = now.AddSeconds(seconds), TimerDuration = TimeSpan.FromSeconds(seconds) };
                return true;
            }
        }
        return false;
    }
    private static bool ReadTimer(string[] words, int index, bool open, bool prefix, bool ru, double total, double previousFactor, out double seconds)
    {
        seconds = 0;
        if (index >= words.Length) return prefix && previousFactor > 1;
        string number = words[index];
        bool partialNumber = Regex.IsMatch(number, @"^[0-9]{1,8}(?:[.,][0-9]{0,3})?$");
        if (!partialNumber || !double.TryParse(number.TrimEnd('.', ',').Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double amount) || amount > 31536000) return false;
        bool completeNumber = !number.EndsWith('.') && !number.EndsWith(',');
        if (index == words.Length - 1) return prefix && (open || completeNumber);
        if (!completeNumber) return false;
        var units = ru ? RuUnits : EnUnits;
        string unit = words[index + 1];
        foreach (var candidate in units.Where(u => u.Factor < previousFactor && total + amount * u.Factor <= 31536000))
        {
            double next = total + amount * candidate.Factor;
            if (index + 1 == words.Length - 1)
            {
                if (prefix && open && candidate.Word.StartsWith(unit, StringComparison.Ordinal) && (next >= 1 || candidate.Factor > 1)) return true;
                if (unit == candidate.Word && next >= 1) { seconds = next; return true; }
            }
            else if (unit == candidate.Word && candidate.Factor > 1)
            {
                int nextIndex = index + 2;
                string join = ru ? "и" : "and";
                if (prefix && open && nextIndex == words.Length - 1 && join.StartsWith(words[nextIndex], StringComparison.Ordinal)) return true;
                if (words[nextIndex] == join) nextIndex++;
                if (ReadTimer(words, nextIndex, open, prefix, ru, next, candidate.Factor, out seconds)) return true;
            }
        }
        return false;
    }
    private static bool ReadAlarm(string[] words, int index, bool open, bool prefix, bool ru, out int hour, out int minute)
    {
        hour = minute = 0;
        if (index == words.Length) return prefix;
        string time = words[index];
        if (!Regex.IsMatch(time, @"^[0-9]{1,2}(?:[:.][0-9]{0,2})?$")) return false;
        var pieces = time.Split(':', '.');
        hour = int.Parse(pieces[0], CultureInfo.InvariantCulture);
        if (hour > 23 || pieces.Length > 1 && pieces[1].Length > 0 && pieces[1][0] > '5') return false;
        bool complete = pieces.Length == 1 || pieces[1].Length == 2;
        if (pieces.Length > 1 && pieces[1].Length > 0) minute = int.Parse(pieces[1], CultureInfo.InvariantCulture);
        if (index == words.Length - 1) return complete || prefix && open;
        if (!complete) return false;
        if (pieces.Length == 1 && index + 1 < words.Length)
        {
            int next = index + 1;
            if (ru && words[next] is "час" or "часа" or "часов") next++;
            if (next < words.Length && int.TryParse(words[next], out int spokenMinute) && spokenMinute is >= 0 and <= 59)
            {
                minute = spokenMinute;
                if (next + 1 == words.Length) return true;
                if (!ru && hour is >= 1 and <= 12 && next + 2 == words.Length)
                {
                    string ending = words[next + 1];
                    if (prefix && open && new[] { "am", "pm" }.Any(x => x.StartsWith(ending, StringComparison.Ordinal))) return true;
                    if (ending is "am" or "pm") { hour = hour % 12 + (ending == "pm" ? 12 : 0); return true; }
                }
                if (ru && next + 2 == words.Length && new[] { "минута", "минуту", "минуты", "минут", "мин" }.Any(u => u == words[next + 1] || prefix && open && u.StartsWith(words[next + 1], StringComparison.Ordinal))) return true;
                return false;
            }
        }
        if (index + 2 != words.Length) return false;
        var suffixes = ru ? pieces.Length == 1 ? new[] { "час", "часа", "часов" } : Array.Empty<string>() : hour is >= 1 and <= 12 ? new[] { "am", "pm" } : Array.Empty<string>();
        string suffix = words[index + 1];
        if (prefix && open && suffixes.Any(s => s.StartsWith(suffix, StringComparison.Ordinal))) return true;
        if (!suffixes.Contains(suffix)) return false;
        if (!ru) hour = hour % 12 + (suffix == "pm" ? 12 : 0);
        return true;
    }
}
