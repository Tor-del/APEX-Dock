using System.Collections.Generic;
using System.Linq;

namespace ApexDock;

internal static class DockLayout
{
    public static List<string> Order(IEnumerable<string>? saved, bool spacer = false)
    {
        string[] defaults = { "pinned", "windows", "clock", "reminders" };
        if (spacer) defaults = defaults.Append("spacer").ToArray();
        return (saved ?? defaults).Where(defaults.Contains).Distinct().Concat(defaults).Distinct().ToList();
    }
    public static string Name(string section) => section switch
    {
        "pinned" => L.T("Закреплённые приложения", "Pinned apps"),
        "windows" => L.T("Остальные окна", "Other windows"),
        "clock" => L.T("Часы и дата", "Clock and date"),
        "spacer" => L.T("Свободное место", "Flexible space"),
        _ => L.T("Таймеры и будильники", "Timers and alarms")
    };
}
