using System;

namespace ApexDock;

internal static class WindowAge
{
    private static (DateTimeOffset? Started, bool Approximate) Resolve(WindowEntry window, string source) => source switch
    {
        "process" => (window.ProcessStartedAt ?? (window.ExactWindowTime ? null : window.StartedAt), false),
        "window" => window.ExactWindowTime ? (window.StartedAt, false) : (window.WindowObservedAt, true),
        _ => (window.StartedAt, false)
    };

    public static string Format(WindowEntry window, DateTimeOffset now, bool compact = false, bool ignoreSeconds = false, string source = "auto")
    {
        var (started, approximate) = Resolve(window, source);
        if (started is null) return "—";
        var elapsed = now - started.Value;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        string time = ignoreSeconds ? $"{elapsed.Hours:00}:{elapsed.Minutes:00}" : $"{elapsed.Hours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        string day = L.T("д", "d");
        string formatted = elapsed.TotalDays < 1 ? time : compact ? $"{(int)elapsed.TotalDays}{day} {elapsed.Hours:00}:{elapsed.Minutes:00}" : $"{(int)elapsed.TotalDays}{day} {time}";
        return approximate ? "≥" + formatted : formatted;
    }
    public static string Explanation(WindowEntry window, string source = "auto") => Resolve(window, source) switch
    {
        (null, _) => L.T("Время запуска недоступно."),
        (_, true) => L.T("Окно уже было открыто при запуске dock. Показано время с первого обнаружения; фактический возраст окна больше.", "This window was already open when dock started. Time since first detection is shown; the window is older."),
        _ when source == "process" => L.T("Время с момента запуска процесса.", "Time since the process started."),
        _ => window.ExactWindowTime ? L.T("Время с момента открытия окна.") : L.T("Время работы процесса: окно существовало до запуска dock, точное время его открытия недоступно.")
    };
}
