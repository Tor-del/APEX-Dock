using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ApexDock;

internal static class L
{
    public static string Language { get; private set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru" ? "ru" : "en";
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "ru" ? "ru-RU" : "en-US");
    public static void Initialize()
    {
        try { string path = Path.Combine(Log.DirectoryPath, "language.ini"); if (File.Exists(path)) Language = File.ReadAllText(path).Trim() == "ru" ? "ru" : "en"; else if (File.Exists(Path.Combine(Log.DirectoryPath, "settings.json"))) Language = "ru"; }
        catch (IOException e) { Log.Write(e.Message); }
        catch (UnauthorizedAccessException e) { Log.Write(e.Message); }
        CultureInfo.CurrentUICulture = Culture; CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }
    public static void SetLanguage(string value)
    {
        Language = value == "ru" ? "ru" : "en";
        CultureInfo.CurrentUICulture = Culture; CultureInfo.DefaultThreadCurrentUICulture = Culture;
        Directory.CreateDirectory(Log.DirectoryPath); File.WriteAllText(Path.Combine(Log.DirectoryPath, "language.ini"), Language);
    }
    public static string T(string russian, string english) => Language == "ru" ? russian : english;
    public static string T(string russian) => Language == "ru" ? russian : English.GetValueOrDefault(russian, russian);
    internal static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        ["Настройки…"] = "Settings…", ["Добавить ярлык…"] = "Add shortcut…", ["Вернуть на основной монитор"] = "Move to primary display", ["Выход"] = "Exit",
        ["Импорт с панели задач…"] = "Import taskbar shortcuts…", ["Импорт с панели задач"] = "Import taskbar shortcuts", ["Отмена"] = "Cancel", ["Импортировать"] = "Import",
        ["Доступных ярлыков панели задач не найдено."] = "No available taskbar shortcuts were found.",
        ["Выберите ярлыки для копирования в dock. Исходные закрепления Windows сохранятся.\nПриложения без LNK-ярлыка могут отсутствовать в списке."] = "Select shortcuts to copy to the dock. Your Windows taskbar stays unchanged.\nApps without an LNK shortcut may be missing from this list.",
        ["Показать и активировать"] = "Show and activate", ["Восстановить"] = "Restore", ["Свернуть"] = "Minimize", ["Развернуть"] = "Maximize", ["Закрыть окно"] = "Close window",
        ["Завершить процесс…"] = "End process…", ["Завершить процесс"] = "End process", ["Запустить ещё раз"] = "Launch again", ["Закрепить на панели"] = "Pin to dock", ["Открепить ярлык"] = "Unpin shortcut", ["Открепить приложение"] = "Unpin app",
        ["Ярлык"] = "Shortcut", ["Свёрнуто"] = "Minimized", ["Активно"] = "Active", ["Открыто"] = "Open",
        ["\nКлик: показать/свернуть · колесо: новый запуск\nУдержание файла: показать окно"] = "\nClick: show/minimize · middle click: launch again\nHover with file: show window",
        ["\nКлик: запустить"] = "\nClick: launch", ["\nОтпустить файл: открыть через приложение"] = "\nDrop file: open with app",
        ["Приложения и ярлыки|*.exe;*.lnk;*.url"] = "Apps and shortcuts|*.exe;*.lnk;*.url",
        ["Время запуска недоступно."] = "Start time is unavailable.", ["Время с момента открытия окна."] = "Time since the window opened.",
        ["Время работы процесса: окно существовало до запуска dock, точное время его открытия недоступно."] = "Process uptime: the window existed before the dock started, so its exact opening time is unavailable.",
        ["Это окно уже закрыто."] = "This window has already closed.", ["Окно уже закрыто или изменилось. Откройте меню заново."] = "The window closed or changed. Reopen the menu.",
        ["Невозможно безопасно определить процесс для завершения."] = "Unable to safely identify the process to end.", ["Процесс уже изменился. Откройте меню заново."] = "The process has changed. Reopen the menu.",
        ["Не удалось определить путь приложения."] = "Unable to determine the application path.",
        ["Процесс "] = "Process ",
        ["Добавьте EXE, LNK или URL-ярлык."] = "Add an EXE, LNK or URL shortcut.",
        ["Не удалось определить EXE этого окна."] = "Unable to determine this window's executable.",
        ["Для передачи файла нужен ярлык с однозначным EXE."] = "Opening a file requires a shortcut with an unambiguous executable.",
        ["\n\nНе удалось импортировать:\n"] = "\n\nCould not import:\n",
        ["APEX Dock — ошибка"] = "APEX Dock — error", ["APEX Dock — прототип"] = "APEX Dock — prototype",
        ["Перетащите панель · слой рабочего стола"] = "Drag the dock · desktop layer", ["Слой рабочего стола недоступен · обычное окно"] = "Desktop layer unavailable · regular window"
    };
}
