using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexDock;

internal sealed class RemindersWindow : Window
{
    private sealed record Card(Border Root, TextBlock Status, Button? Pause, TextBlock? Repeat);
    private readonly Settings settings;
    private readonly Action changed;
    private readonly StackPanel list = new();
    private readonly ScrollViewer listScroller = new();
    private readonly TextBlock count = new();
    private readonly Dictionary<string, Card> cards = new();
    private readonly DispatcherTimer namesSave = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private static readonly DayOfWeek[] Days = Enumerable.Range(0, 7).Select(i => (DayOfWeek)((i + 1) % 7)).ToArray();

    public RemindersWindow(Settings settings, Action changed)
    {
        this.settings = settings; this.changed = changed;
        Title = L.T("Таймеры и будильники", "Timers and alarms"); Width = 880; Height = Math.Min(780, SystemParameters.WorkArea.Height - 40);
        MinWidth = 760; MinHeight = 480; MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 40);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Appearance.StyleWindow(this);
        var root = new Grid { Margin = new Thickness(24) }; Content = root;
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(new TextBlock { Text = Title, FontSize = 25, Margin = new Thickness(0, 0, 0, 24) });
        var body = new Grid(); Grid.SetRow(body, 1); root.Children.Add(body);
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); body.ColumnDefinitions.Add(new ColumnDefinition());
        var create = new StackPanel(); body.Children.Add(new ScrollViewer { Content = create, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        create.Children.Add(Label(L.T("Создать событие", "Create reminder"), 16, new Thickness(0, 0, 0, 14)));
        var tabs = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 22) }; create.Children.Add(tabs);
        var form = new ContentControl(); create.Children.Add(form);
        var panels = new[] { TimerForm(), AlarmForm(), CommandForm() };
        var names = new[] { L.T("Таймер", "Timer"), L.T("Будильник", "Alarm"), L.T("Команда", "Command") };
        var tabButtons = new List<Button>();
        void Select(int selected)
        {
            form.Content = panels[selected];
            for (int i = 0; i < tabButtons.Count; i++) tabButtons[i].Background = i == selected ? Appearance.Brush("HoverBrush") : Brushes.Transparent;
        }
        for (int i = 0; i < names.Length; i++)
        {
            int index = i; var tab = ActionButton(names[i], "ReminderTab" + i); tab.Margin = new Thickness(0, 0, i == 2 ? 0 : 5, 0);
            tab.Click += (_, _) => Select(index); tabButtons.Add(tab); tabs.Children.Add(tab);
        }
        Select(2);
        var events = new Grid(); Grid.SetColumn(events, 2); body.Children.Add(events);
        events.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); events.RowDefinitions.Add(new RowDefinition());
        count.FontSize = 16; count.Margin = new Thickness(0, 0, 0, 14); events.Children.Add(count);
        listScroller.Content = list; listScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; listScroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        AutomationProperties.SetAutomationId(list, "ReminderCards"); Grid.SetRow(listScroller, 1); events.Children.Add(listScroller);
        var note = Label(L.T("События сохраняются. Dock должен быть запущен; после сна пропущенное событие сработает при пробуждении.", "Reminders are saved. Keep the dock running; events missed during sleep will alert on wake."), 11, new Thickness(0, 20, 0, 0));
        note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); Grid.SetRow(note, 2); root.Children.Add(note);
        namesSave.Tick += (_, _) => { namesSave.Stop(); Save(); }; timer.Tick += (_, _) => Update(); timer.Start(); Closed += (_, _) => { timer.Stop(); namesSave.Stop(); settings.Save(); changed(); }; Update();
    }
    private static TextBlock Label(string text, double size = 13, Thickness? margin = null) => new() { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0, 0, 0, 8) };
    private static Button ActionButton(string text, string id)
    {
        var button = new Button { Content = text, Padding = new Thickness(10, 10, 10, 10), Focusable = true, IsTabStop = true };
        AutomationProperties.SetAutomationId(button, id); return button;
    }
    private StackPanel TimerForm()
    {
        var panel = new StackPanel(); var name = NameField(panel, "NewTimerName"); panel.Children.Add(Label(L.T("Длительность в минутах", "Duration in minutes")));
        var minutes = new TextBox { Text = "20", FontSize = 28, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 16) };
        AutomationProperties.SetAutomationId(minutes, "TimerMinutes"); panel.Children.Add(minutes);
        var loop = new CheckBox { Content = L.T("Повторять звук до ОК", "Repeat sound until OK"), IsChecked = true, Margin = new Thickness(0, 0, 0, 16) }; AutomationProperties.SetAutomationId(loop, "NewTimerRepeatSound"); panel.Children.Add(loop);
        var add = ActionButton(L.T("Запустить таймер", "Start timer"), "AddTimer"); panel.Children.Add(add);
        bool Valid(out double value) => double.TryParse(minutes.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) && value > 0 && value <= 525600;
        minutes.TextChanged += (_, _) => add.IsEnabled = Valid(out _);
        add.Click += (_, _) => { if (Valid(out double value)) Add(new Reminder { Due = DateTimeOffset.Now.AddMinutes(value), TimerDuration = TimeSpan.FromMinutes(value), Label = name.Text.Trim(), RepeatSound = loop.IsChecked == true }); };
        var note = Label(L.T("Таймер можно поставить на паузу и продолжить на его карточке справа.", "Pause or resume a timer on its card on the right."), 12, new Thickness(0, 18, 0, 0)); note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(note); return panel;
    }
    private StackPanel AlarmForm()
    {
        var panel = new StackPanel(); var name = NameField(panel, "NewAlarmName"); panel.Children.Add(Label(L.T("Местное время · ЧЧ:ММ", "Local time · HH:mm")));
        var at = new TextBox { Text = "08:00", FontSize = 28, Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 18) };
        AutomationProperties.SetAutomationId(at, "AlarmTime"); panel.Children.Add(at);
        panel.Children.Add(Label(L.T("Повторять по дням", "Repeat on days")));
        int selected = 0; panel.Children.Add(Weekdays(0, "NewAlarmDay", days => selected = days));
        var note = Label(L.T("Без выбранных дней — один раз, в ближайшее указанное время.", "No days selected means a one-time alarm at the next occurrence."), 12, new Thickness(0, 10, 0, 18)); note.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(note);
        var add = ActionButton(L.T("Добавить будильник", "Add alarm"), "AddAlarm"); panel.Children.Add(add);
        bool Valid(out TimeSpan time) => TimeSpan.TryParseExact(at.Text.Trim(), new[] { @"h\:mm", @"hh\:mm" }, CultureInfo.InvariantCulture, out time) && time.TotalHours < 24;
        at.TextChanged += (_, _) => add.IsEnabled = Valid(out _);
        add.Click += (_, _) => { if (Valid(out var time) && ReminderParser.TryAlarm(time.Hours, time.Minutes, DateTimeOffset.Now, out var item)) { item!.Label = name.Text.Trim(); item.SetRepeatDays(selected, DateTimeOffset.Now); Add(item); } }; return panel;
    }
    private TextBox NameField(StackPanel panel, string id)
    {
        panel.Children.Add(Label(L.T("Имя · необязательно", "Name · optional")));
        var field = new TextBox { MaxLength = 80, Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 16) };
        AutomationProperties.SetAutomationId(field, id); panel.Children.Add(field); return field;
    }
    private StackPanel CommandForm()
    {
        var panel = new StackPanel(); var name = NameField(panel, "NewCommandName"); panel.Children.Add(Label(L.T("Команда на русском или английском", "Command in Russian or English")));
        var phrase = new CommandTextBox { FontSize = 15, Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(phrase, "ReminderPhrase"); panel.Children.Add(phrase);
        var loop = new CheckBox { Content = L.T("Повторять звук таймера до ОК", "Repeat timer sound until OK"), IsChecked = true, Margin = new Thickness(0, 0, 0, 12) }; AutomationProperties.SetAutomationId(loop, "NewCommandRepeatSound"); panel.Children.Add(loop);
        var hint = Label(L.T("Событие создастся автоматически после паузы 1,5 с. Enter — сразу.", "Reminders are created after a 1.5 second pause. Enter creates immediately."), 12); hint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); panel.Children.Add(hint);
        var auto = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        bool adding = false;
        void Parse()
        {
            auto.Stop(); if (adding || !phrase.IsVisible || !ReminderParser.TryParse(phrase.Text, DateTimeOffset.Now, out var item)) return;
            adding = true; item!.Label = name.Text.Trim(); item.RepeatSound = loop.IsChecked == true; Add(item); phrase.Clear(); name.Clear(); adding = false;
            hint.Text = L.T("Создано. Можно ввести следующую команду.", "Created. You can enter another command.");
        }
        void Schedule()
        {
            auto.Stop(); if (adding) return;
            if (ReminderParser.TryParse(phrase.Text, DateTimeOffset.Now, out _)) { hint.Text = L.T("Распознано. Создам после паузы 1,5 с…", "Recognized. Creating after a 1.5 second pause…"); if (phrase.IsVisible) auto.Start(); }
            else hint.Text = L.T("Например: «Таймер через одну минуту» или «Будильник на восемь тридцать».", "Try ‘Timer for one minute’ or ‘Alarm at eight thirty’.");
        }
        auto.Tick += (_, _) => Parse(); phrase.TextChanged += (_, _) => Schedule(); name.TextChanged += (_, _) => Schedule();
        loop.Checked += (_, _) => Schedule(); loop.Unchecked += (_, _) => Schedule();
        phrase.Tag = L.T("Таймер через 20 минут", "Timer for 20 minutes");
        phrase.Loaded += (_, _) => { Schedule(); Dispatcher.BeginInvoke(() => { if (phrase.IsVisible) { phrase.Focus(); Keyboard.Focus(phrase); } }); }; phrase.Unloaded += (_, _) => auto.Stop(); Closed += (_, _) => auto.Stop();
        phrase.Rejected += () => hint.Text = L.T("Этот ввод здесь недопустим.", "That input is not valid here.");
        phrase.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Parse(); e.Handled = true; } else if (e.Key == Key.Escape) { auto.Stop(); phrase.Clear(); e.Handled = true; } };
        foreach (string example in new[] { L.T("Таймер через одну минуту", "Timer for one minute"), L.T("Таймер через двадцать минут", "Timer for twenty minutes"), L.T("Будильник на восемь тридцать", "Alarm at eight thirty") })
        {
            var sample = ActionButton(example, "CommandExample"); sample.FontSize = 12; sample.Margin = new Thickness(0, 4, 0, 4);
            sample.Click += (_, _) => { phrase.Text = example; phrase.Focus(); phrase.CaretIndex = phrase.Text.Length; }; panel.Children.Add(sample);
        }
        return panel;
    }
    private FrameworkElement Weekdays(int initial, string prefix, Action<int> update)
    {
        int selected = initial; var panel = new WrapPanel();
        foreach (var day in Days)
        {
            int mask = 1 << (int)day;
            var toggle = new ToggleButton { Content = Reminder.DayName(day), Width = 34, Height = 32, FontSize = 11, Margin = new Thickness(0, 0, 4, 4), Style = (Style)FindResource("DayButton"), IsChecked = (initial & mask) != 0, ToolTip = L.Culture.DateTimeFormat.DayNames[(int)day] };
            AutomationProperties.SetAutomationId(toggle, prefix + (int)day);
            toggle.Checked += (_, _) => { selected |= mask; update(selected); }; toggle.Unchecked += (_, _) => { selected &= ~mask; update(selected); }; panel.Children.Add(toggle);
        }
        return panel;
    }
    private void Save() { settings.Save(); changed(); Update(); }
    private void Add(Reminder item) { item.AssignDefaultName(DateTimeOffset.Now); settings.Reminders.Add(item); Save(); listScroller.ScrollToBottom(); }
    private Card CreateCard(Reminder item)
    {
        var root = new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 6, 10), Tag = item.Id };
        root.SetResourceReference(Border.BackgroundProperty, "CardBrush"); AutomationProperties.SetAutomationId(root, "ReminderCard:" + item.Id);
        var grid = new Grid(); root.Child = grid;
        for (int i = 0; i < 4; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new Grid(); heading.ColumnDefinitions.Add(new ColumnDefinition()); heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var name = new TextBox { Text = item.Label, Tag = item.Kind == "timer" ? L.T("Таймер", "Timer") : L.T("Будильник", "Alarm"), MaxLength = 80, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetAutomationId(name, "ReminderName:" + item.Id);
        name.TextChanged += (_, _) => { item.Label = name.Text.Trim(); namesSave.Stop(); namesSave.Start(); }; heading.Children.Add(name);
        var actions = new StackPanel { Orientation = Orientation.Horizontal }; Grid.SetColumn(actions, 1); heading.Children.Add(actions); grid.Children.Add(heading);
        Button? pause = null;
        if (item.Kind == "timer")
        {
            pause = ActionButton("Ⅱ", "PauseReminder:" + item.Id); pause.Width = 32; pause.Height = 32; pause.Padding = new Thickness(0); pause.Margin = new Thickness(0, 0, 6, 0);
            pause.Click += (_, _) => { if (item.Paused) item.Resume(DateTimeOffset.Now); else item.Pause(DateTimeOffset.Now); Save(); }; actions.Children.Add(pause);
        }
        var cancel = new Button { Content = Glyphs.Close(), Width = 32, Height = 32, Style = (Style)FindResource("OutlinedCloseButton"), ToolTip = L.T("Отменить", "Cancel"), Focusable = true, IsTabStop = true };
        AutomationProperties.SetAutomationId(cancel, "CancelReminder:" + item.Id);
        cancel.Click += (_, _) => { settings.Reminders.Remove(item); Save(); }; actions.Children.Add(cancel);
        var status = Label("", item.Kind == "timer" ? 25 : 20, new Thickness(0, 10, 0, 0)); status.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); Grid.SetRow(status, 1); grid.Children.Add(status);
        TextBlock? repeat = null;
        if (item.Kind == "alarm")
        {
            var weekdays = Weekdays(item.RepeatDays, "RepeatDay:" + item.Id + ":", days => { item.SetRepeatDays(days, DateTimeOffset.Now); Save(); });
            weekdays.Margin = new Thickness(0, 14, 0, 0); Grid.SetRow(weekdays, 2); grid.Children.Add(weekdays);
            repeat = Label("", 11, new Thickness(0, 5, 0, 0)); repeat.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); Grid.SetRow(repeat, 3); grid.Children.Add(repeat);
        }
        return new Card(root, status, pause, repeat);
    }
    private void Update()
    {
        count.Text = L.T("События", "Reminders") + $" · {settings.Reminders.Count}";
        foreach (string id in cards.Keys.Where(id => settings.Reminders.All(r => r.Id != id)).ToArray()) { list.Children.Remove(cards[id].Root); cards.Remove(id); }
        if (settings.Reminders.Count > 0)
        {
            foreach (var empty in list.Children.OfType<TextBlock>().ToArray()) list.Children.Remove(empty);
            foreach (var item in settings.Reminders)
            {
                if (!cards.TryGetValue(item.Id, out var card)) { card = CreateCard(item); cards.Add(item.Id, card); list.Children.Add(card.Root); }
                card.Status.Text = item.Status(DateTimeOffset.Now);
                if (card.Repeat is not null) card.Repeat.Text = item.RepeatDescription;
                if (card.Pause is not null)
                {
                    card.Pause.Content = item.Paused ? "▶" : "Ⅱ";
                    card.Pause.ToolTip = item.Paused ? L.T("Продолжить", "Resume") : L.T("Пауза", "Pause");
                    AutomationProperties.SetName(card.Pause, (string)card.Pause.ToolTip);
                    card.Pause.IsEnabled = !item.Fired && (item.Paused || item.Due > DateTimeOffset.Now);
                }
            }
        }
        else if (list.Children.Count == 0)
        {
            var empty = Label(L.T("Пока нет событий.\nСоздайте таймер или будильник слева.", "No reminders yet.\nCreate a timer or alarm on the left."), 14, new Thickness(0, 16, 0, 0)); empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); list.Children.Add(empty);
        }
    }
}
