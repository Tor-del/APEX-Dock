using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexDock;

internal sealed class SettingsWindow : Window
{
    public SettingsWindow(Settings settings, Action changed, Action? importTaskbar = null, Action? restart = null, UpdateController? updates = null, Action? reset = null)
    {
        Title = L.T("APEX Dock — настройки", "APEX Dock — settings");
        Width = 760; Height = 650; MinWidth = 650; MinHeight = 420;
        MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 40);
        WindowStartupLocation = WindowStartupLocation.CenterScreen; ShowInTaskbar = false;
        Appearance.StyleWindow(this);
        var root = new Grid { Margin = new Thickness(24) }; Content = root;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition());
        root.Children.Add(new TextBlock { Text = L.T("Настройки", "Settings"), FontSize = 26, Margin = new Thickness(0, 0, 0, 22) });
        var body = new Grid(); Grid.SetRow(body, 1); root.Children.Add(body);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) }); body.ColumnDefinitions.Add(new ColumnDefinition());
        var nav = new ListBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0, 0, 20, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        nav.SetResourceReference(ForegroundProperty, "TextBrush"); body.Children.Add(nav);
        var page = new ContentControl(); Grid.SetColumn(page, 1); body.Children.Add(page);
        var pages = new System.Collections.Generic.List<ScrollViewer>();
        StackPanel Section(string ru, string en)
        {
            nav.Items.Add(new ListBoxItem { Content = L.T(ru, en), Padding = new Thickness(10, 14, 10, 14) });
            var panel = new StackPanel { Margin = new Thickness(4, 2, 14, 8) };
            panel.Children.Add(new TextBlock { Text = L.T(ru, en), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 20) });
            pages.Add(new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            ((ListBoxItem)nav.Items[nav.Items.Count - 1]).Tag = panel; return panel;
        }
        void Note(StackPanel panel, string ru, string en) { var note = new TextBlock { Text = L.T(ru, en), TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 18) }; note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(note); }
        CheckBox Switch(StackPanel panel, string ru, string en, string id, bool initial, Action<bool> update)
        {
            var control = new CheckBox { Content = new TextBlock { Text = L.T(ru, en), TextWrapping = TextWrapping.Wrap }, IsChecked = initial, Margin = new Thickness(0, 3, 0, 20) };
            AutomationProperties.SetAutomationId(control, id);
            control.Checked += (_, _) => { update(true); changed(); }; control.Unchecked += (_, _) => { update(false); changed(); };
            panel.Children.Add(control); return control;
        }
        Slider Slider(StackPanel panel, string ru, string en, string id, double min, double max, double initial, Action<double> update, string suffix = "")
        {
            var label = new TextBlock { Margin = new Thickness(0, 0, 0, 8), FontSize = 13 };
            void Label(double value) => label.Text = L.T(ru, en) + $"   {value:0}{suffix}";
            Label(initial); panel.Children.Add(label);
            var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(initial, min, max), TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 22), IsMoveToPointEnabled = true };
            AutomationProperties.SetAutomationId(slider, id); AutomationProperties.SetName(slider, L.T(ru, en));
            slider.ValueChanged += (_, e) => { Label(e.NewValue); update(e.NewValue); changed(); }; panel.Children.Add(slider); return slider;
        }
        ComboBox Choice(StackPanel panel, string ru, string en, string id, string[] keys, string[] names, string selected, Action<string> update)
        {
            panel.Children.Add(new TextBlock { Text = L.T(ru, en), Margin = new Thickness(0, 0, 0, 8) });
            var combo = new ComboBox { ItemsSource = names, SelectedIndex = Math.Max(0, Array.IndexOf(keys, selected)), Margin = new Thickness(0, 0, 0, 20), Padding = new Thickness(10), MinHeight = 36 };
            AutomationProperties.SetAutomationId(combo, id); combo.SelectionChanged += (_, _) => { if (combo.SelectedIndex >= 0) { update(keys[combo.SelectedIndex]); changed(); } }; panel.Children.Add(combo); return combo;
        }
        var general = Section("Общие", "General");
        Switch(general, "Поверх всех окон", "Always on top", "AlwaysOnTop", settings.AlwaysOnTop, value => settings.AlwaysOnTop = value);
        var startup = new StartupRegistration(); CheckBox? startupSwitch = null; bool reverting = false;
        startupSwitch = Switch(general, "Запускать при входе в Windows", "Start with Windows", "StartWithWindows", startup.Enabled, value =>
        {
            if (reverting) return;
            try { startup.SetEnabled(value); }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { reverting = true; startupSwitch!.IsChecked = startup.Enabled; reverting = false; MessageBox.Show(this, e.Message, Title); }
        });
        Note(general, "Если режим поверх окон выключен, dock находится на уровне рабочего стола.", "When always on top is disabled, the dock stays at desktop level.");
        var import = new Button { Content = L.T("Импортировать ярлыки с панели задач…", "Import taskbar shortcuts…"), Padding = new Thickness(12), Focusable = true, IsEnabled = importTaskbar is not null };
        AutomationProperties.SetAutomationId(import, "ImportTaskbar"); import.Click += (_, _) => importTaskbar?.Invoke(); general.Children.Add(import);
        var look = Section("Оформление", "Appearance");
        Choice(look, "Тема", "Theme", "Theme", new[] { "system", "light", "dark" }, new[] { L.T("Как в системе", "Use system setting"), L.T("Светлая", "Light"), L.T("Тёмная", "Dark") }, settings.Theme, value => { settings.Theme = value; });
        AccentSelector? palette = null;
        Switch(look, "Системный цвет акцента", "Use system accent color", "UseSystemAccent", settings.UseSystemAccent, value => { settings.UseSystemAccent = value; if (palette is not null) palette.IsEnabled = !value; });
        palette = new AccentSelector(settings.AccentColor, value => { settings.AccentColor = value; changed(); }) { IsEnabled = !settings.UseSystemAccent };
        look.Children.Add(palette);
        Switch(look, "Прозрачность и размытие", "Transparency and blur", "GlassEnabled", settings.GlassEnabled, value => settings.GlassEnabled = value);
        Slider(look, "Прозрачность", "Transparency", "GlassTransparency", 0, 100, settings.GlassTransparency, value => settings.GlassTransparency = value, "%");
        Slider(look, "Сила размытия", "Blur strength", "BlurAmount", 0, 64, settings.BlurAmount, value => settings.BlurAmount = value);
        var rows = Section("Панель и окна", "Dock and windows");
        Slider? widthSlider = null; CheckBox? closeSwitch = null; bool syncing = false;
        double MinimumWidth() => Math.Max(80, settings.IconSize + (settings.ShowWindowTitles ? settings.ShowCloseButtons ? 88 : 60 : 40));
        void StoreWidth(double value) { if (settings.ShowWindowTitles) settings.PanelWidth = value; else settings.CompactPanelWidth = value; }
        Switch(rows, "Показывать названия окон", "Show window titles", "ShowWindowTitles", settings.ShowWindowTitles, value => { settings.ShowWindowTitles = value; if (closeSwitch is not null) closeSwitch.IsEnabled = value; if (widthSlider is not null) { syncing = true; widthSlider.Minimum = MinimumWidth(); widthSlider.Value = value ? settings.PanelWidth : settings.CompactPanelWidth; StoreWidth(widthSlider.Value); syncing = false; } });
        closeSwitch = Switch(rows, "Крестик закрытия при наведении", "Show close button on hover", "ShowCloseButtons", settings.ShowCloseButtons, value => { settings.ShowCloseButtons = value; if (widthSlider is not null) widthSlider.Minimum = MinimumWidth(); }); closeSwitch.IsEnabled = settings.ShowWindowTitles;
        Note(rows, "Левый клик по крестику закрывает окно. Средний клик завершает весь процесс.", "Left click on the close button closes the window. Middle click ends its entire process.");
        Switch(rows, "Показывать имя процесса", "Show process name", "ShowProcessName", settings.ShowProcessName, value => settings.ShowProcessName = value);
        CheckBox? minutesOnly = null;
        var ageSourcePanel = new StackPanel();
        Switch(rows, "Показывать время работы окон", "Show window uptime", "ShowWindowAge", settings.ShowWindowAge, value => { settings.ShowWindowAge = value; ageSourcePanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed; if (minutesOnly is not null) minutesOnly.Visibility = value ? Visibility.Visible : Visibility.Collapsed; });
        rows.Children.Add(ageSourcePanel);
        Choice(ageSourcePanel, "Отсчитывать время", "Measure elapsed time from", "WindowAgeSource", new[] { "auto", "process", "window" }, new[] { L.T("Автоматически · как раньше", "Automatic · original behavior"), L.T("Запуска процесса", "Process start"), L.T("Открытия окна", "Window creation") }, settings.WindowAgeSource, value => settings.WindowAgeSource = value);
        Note(ageSourcePanel, "Для ранее открытых окон знак ≥ означает время с первого обнаружения dock. Точный возраст доступен для новых окон.", "For pre-existing windows, ≥ means time since dock first detected them. Exact age is available for new windows.");
        ageSourcePanel.Visibility = settings.ShowWindowAge ? Visibility.Visible : Visibility.Collapsed;
        minutesOnly = Switch(rows, "Без секунд · обновлять раз в минуту", "Hide seconds · update once per minute", "IgnoreWindowAgeSeconds", settings.IgnoreWindowAgeSeconds, value => settings.IgnoreWindowAgeSeconds = value);
        minutesOnly.Visibility = settings.ShowWindowAge ? Visibility.Visible : Visibility.Collapsed;
        Slider(rows, "Размер иконок", "Icon size", "IconSize", 20, 96, settings.IconSize, value => { settings.IconSize = value; if (widthSlider is not null) widthSlider.Minimum = MinimumWidth(); }, " px");
        widthSlider = Slider(rows, "Ширина панели", "Dock width", "PanelWidth", MinimumWidth(), 640, settings.ShowWindowTitles ? settings.PanelWidth : settings.CompactPanelWidth, value => { if (!syncing) StoreWidth(value); }, " px");
        var pixels = new StackPanel(); var percent = new StackPanel();
        void HeightFields() { pixels.Visibility = settings.HeightMode == "pixels" ? Visibility.Visible : Visibility.Collapsed; percent.Visibility = settings.HeightMode == "percent" ? Visibility.Visible : Visibility.Collapsed; }
        Choice(rows, "Высота панели", "Dock height", "HeightMode", new[] { "auto", "pixels", "percent" }, new[] { L.T("Автоматически", "Automatic"), L.T("Фиксированная · пиксели", "Fixed · pixels"), L.T("Фиксированная · проценты экрана", "Fixed · screen percent") }, settings.HeightMode, value => { settings.HeightMode = value; HeightFields(); });
        rows.Children.Add(pixels); rows.Children.Add(percent); HeightFields();
        Slider(pixels, "Высота, пиксели", "Height, pixels", "FixedPanelHeight", 180, 8192, settings.FixedPanelHeight, value => settings.FixedPanelHeight = value, " px");
        Slider(percent, "Высота, проценты экрана", "Height, screen percent", "PanelHeightPercent", 1, 100, settings.PanelHeightPercent, value => settings.PanelHeightPercent = value, "%");
        Note(rows, "В фиксированном режиме панель также можно растянуть за нижнюю ручку. 100% — полная высота монитора.", "In fixed mode, drag the bottom handle to resize. 100% uses the full monitor height.");
        var layout = Section("Расположение", "Layout");
        Switch(layout, "Резервировать место у края экрана", "Reserve space at the screen edge", "ReserveScreenEdge", settings.ReserveScreenEdge, value => settings.ReserveScreenEdge = value);
        Note(layout, "Прижмите dock к левому или правому краю монитора: обычные развёрнутые окна будут учитывать его ширину. При оттаскивании место освобождается.", "Move the dock against the left or right monitor edge: normal maximized windows will respect its width. Drag it away to release the space.");
        Choice(layout, "Начало колонки", "Column starts at", "ColumnStart", new[] { "top", "bottom" }, new[] { L.T("Сверху", "Top"), L.T("Снизу", "Bottom") }, settings.StartFromBottom ? "bottom" : "top", value => settings.StartFromBottom = value == "bottom");
        Note(layout, "Порядок блоков от начала колонки. При начале снизу первый блок будет внизу; окна и ярлыки внутри блоков также располагаются снизу вверх.", "Blocks are listed from the column start. With Bottom selected, the first block is at the bottom; windows and shortcuts within each block also run bottom to top.");
        var orderHost = new ContentControl(); layout.Children.Add(orderHost);
        void ShowOrder() => orderHost.Content = new LayoutOrderPicker(settings, changed);
        ShowOrder();
        Switch(layout, "Растягиваемый блок «Свободное место»", "Flexible space block", "FlexibleSpacer", settings.FlexibleSpacer, value => { settings.FlexibleSpacer = value; settings.SectionOrder = DockLayout.Order(settings.SectionOrder, value); ShowOrder(); });
        var resetLayout = new Button { Content = L.T("Порядок по умолчанию", "Default order"), Padding = new Thickness(12), Focusable = true, IsTabStop = true };
        AutomationProperties.SetAutomationId(resetLayout, "ResetDockLayout");
        resetLayout.Click += (_, _) => { settings.SectionOrder = DockLayout.Order(null, settings.FlexibleSpacer); ShowOrder(); changed(); }; layout.Children.Add(resetLayout);
        Note(layout, "При переполнении прокручивается вся колонка. Часы и события отображаются, когда включены или созданы.", "The entire column scrolls when full. Clock and reminders appear when enabled or created.");
        var clock = Section("Часы и события", "Clock and reminders");
        Switch(clock, "Показывать часы и дату", "Show clock and date", "ShowClock", settings.ShowClock, value => settings.ShowClock = value);
        Switch(clock, "Показывать секунды в часах", "Show clock seconds", "ShowClockSeconds", settings.ShowClockSeconds, value => settings.ShowClockSeconds = value);
        Slider(clock, "Размер шрифта часов", "Clock font size", "ClockFontSize", 12, 192, settings.ClockFontSize, value => settings.ClockFontSize = value, " px");
        Slider(clock, "Размер шрифта даты", "Date font size", "DateFontSize", 8, 64, settings.DateFontSize, value => settings.DateFontSize = value, " px");
        Note(clock, "Нажмите на часы, чтобы задать таймер или будильник. Активные события видны в dock; их расположение задаётся в разделе «Расположение».", "Click the clock to set a timer or alarm. Active reminders appear in the dock; choose their position in Layout.");
        var sounds = Section("Звуки", "Sounds");
        sounds.Children.Add(new SoundPicker(L.T("Звук таймера", "Timer sound"), "TimerSound", settings.TimerSound, value => { settings.TimerSound = value; changed(); }, settings.TimerVolume, value => { settings.TimerVolume = value; changed(); }));
        sounds.Children.Add(new SoundPicker(L.T("Звук будильника", "Alarm sound"), "AlarmSound", settings.AlarmSound, value => { settings.AlarmSound = value; changed(); }, settings.AlarmVolume, value => { settings.AlarmVolume = value; changed(); }));
        Note(sounds, "Выберите встроенный сигнал или WAV-файл до 20 МБ. Файл копируется в данные dock; его можно прослушать перед выбором.", "Choose a built-in tone or a WAV file up to 20 MB. The file is copied to dock data and can be previewed here.");
        var language = Section("Язык", "Language");
        Choice(language, "Язык интерфейса", "Display language", "Language", new[] { "ru", "en" }, new[] { "Русский", "English" }, L.Language, value =>
        {
            Directory.CreateDirectory(Log.DirectoryPath); File.WriteAllText(Path.Combine(Log.DirectoryPath, "language.ini"), value);
            if (value == L.Language) return;
            Dispatcher.BeginInvoke(() =>
            {
                if (!IsVisible || File.ReadAllText(Path.Combine(Log.DirectoryPath, "language.ini")) != value) return;
                var prompt = new LanguageRestartWindow { Owner = this };
                if (prompt.ShowDialog() == true && restart is not null) Dispatcher.BeginInvoke(restart);
            });
        });
        Note(language, "При установке используется язык установщика. Изменение языка здесь применяется после перезапуска dock.", "The installer sets the initial language. Changes here take effect after restarting the dock.");
        var about = Section("О программе", "About");
        about.Children.Add(new TextBlock { Text = "APEX Dock", FontSize = 28, Margin = new Thickness(0, 0, 0, 10) });
        Note(about, "Версия " + AppInfo.Version.ToString(3), "Version " + AppInfo.Version.ToString(3));
        Note(about, "Автор: " + AppInfo.Author + "\nРазработано при поддержке Codex.", "Author: " + AppInfo.Author + "\nDeveloped with support from Codex.");
        var repository = new Button { Content = "GitHub · Tor-del/APEX-Dock", Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12), Focusable = true, IsTabStop = true }; AutomationProperties.SetAutomationId(repository, "OpenGitHub");
        repository.Click += (_, _) => ShellLinks.Open(this, new Uri(AppInfo.Repository)); about.Children.Add(repository);
        var checkUpdate = new Button { Content = L.T("Проверить обновления", "Check for updates"), Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 24), Focusable = true, IsTabStop = true, IsEnabled = updates is not null }; AutomationProperties.SetAutomationId(checkUpdate, "CheckForUpdates"); about.Children.Add(checkUpdate);
        void UpdateState() { checkUpdate.IsEnabled = updates is not null && !updates.IsChecking; checkUpdate.Content = updates?.IsChecking == true ? L.T("Проверяю…", "Checking…") : L.T("Проверить обновления", "Check for updates"); }
        if (updates is not null) { updates.StateChanged += UpdateState; Closed += (_, _) => updates.StateChanged -= UpdateState; UpdateState(); }
        checkUpdate.Click += async (_, _) => { if (updates is not null) await updates.CheckAsync(true); };
        Note(about, "Обновления публикуются в GitHub Releases. Установщик скачивается через браузер и запускается вручную.", "Updates are published on GitHub Releases. Download the installer in your browser and run it manually.");
        var resetButton = new Button { Content = L.T("Сбросить все настройки…", "Reset all settings…"), Padding = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Left, Focusable = true, IsTabStop = true, IsEnabled = reset is not null }; AutomationProperties.SetAutomationId(resetButton, "ResetAllSettings"); about.Children.Add(resetButton);
        resetButton.Click += (_, _) =>
        {
            var confirm = new NoticeWindow(L.T("Сброс всех настроек", "Reset all settings"), L.T("Будут удалены все данные и профили APEX Dock: настройки, закрепления, таймеры, будильники и пользовательские звуки. Приложение перезапустится как при первом запуске.", "All APEX Dock data and profiles will be removed: settings, pins, timers, alarms and custom sounds. The application will restart as a first launch."), true) { Owner = this };
            if (confirm.ShowDialog() == true) Dispatcher.BeginInvoke(() => reset?.Invoke());
        };
        nav.SelectionChanged += (_, _) => { if (nav.SelectedIndex >= 0) page.Content = pages[nav.SelectedIndex]; }; nav.SelectedIndex = 0;
    }
}

internal sealed class LanguageRestartWindow : Window
{
    public LanguageRestartWindow()
    {
        Title = L.T("Перезапустить APEX Dock?", "Restart APEX Dock?"); Width = 450; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = L.T("Язык изменён. Перезапустить приложение сейчас, чтобы применить его? Таймеры и настройки сохранятся.", "The language has changed. Restart now to apply it? Your timers and settings will be kept."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 22) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(actions);
        var later = new Button { Content = L.T("Позже", "Later"), IsCancel = true, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0), Focusable = true, IsTabStop = true };
        var now = new Button { Content = L.T("Перезапустить", "Restart"), IsDefault = true, Padding = new Thickness(14, 10, 14, 10), Focusable = true, IsTabStop = true };
        AutomationProperties.SetAutomationId(now, "RestartForLanguage"); AutomationProperties.SetAutomationId(later, "RestartLater");
        later.Click += (_, _) => DialogResult = false; now.Click += (_, _) => DialogResult = true; actions.Children.Add(later); actions.Children.Add(now);
    }
}
