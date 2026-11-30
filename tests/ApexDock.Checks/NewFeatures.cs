using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ApexDock;

internal static partial class Program
{
    private static void CheckDockTimerActions()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ApexDock;component/GlassTheme.xaml") });
        try
        {
            var timer = new Reminder { Due = DateTimeOffset.Now.AddMinutes(3), TimerDuration = TimeSpan.FromMinutes(3), Label = "Tea", RepeatSound = false };
            int changes = 0, opened = 0;
            var card = new DockReminderCard(timer, () => changes++, () => { }, () => opened++);
            var actions = ((Grid)card.Content).Children.OfType<StackPanel>().Single(p => Grid.GetColumn(p) == 1);
            var button = actions.Children.OfType<Button>().First();
            Check(button.IsEnabled && Equals(button.Content, "Ⅱ"), "running dock timer offers pause");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); card.Update(DateTimeOffset.Now);
            Check(timer.Paused && button.IsEnabled && Equals(button.Content, "▶"), "dock timer pause switches to resume");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); card.Update(DateTimeOffset.Now);
            Check(!timer.Paused && Equals(button.Content, "Ⅱ"), "dock timer resume restores pause");
            timer.Due = DateTimeOffset.Now.AddSeconds(-1);
            ReminderParser.TakeDue(new[] { timer }, DateTimeOffset.Now); card.Update(DateTimeOffset.Now);
            Check(button.IsEnabled && Equals(button.Content, "↻") && Equals(button.ToolTip, L.T("Перезапустить таймер", "Restart timer")) && System.Windows.Automation.AutomationProperties.GetName(button) == (string)button.ToolTip, "finished dock timer offers an accessible restart action");
            var before = DateTimeOffset.Now;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); card.Update(DateTimeOffset.Now);
            Check(!timer.Fired && !timer.Paused && timer.Due >= before.AddMinutes(3) && timer.Due <= DateTimeOffset.Now.AddMinutes(3) && timer.TimerDuration == TimeSpan.FromMinutes(3), "dock restart starts a full original duration after expiry");
            Check(changes == 3 && opened == 0 && timer.Label == "Tea" && !timer.RepeatSound && Equals(button.Content, "Ⅱ"), "dock restart saves the change, keeps timer preferences and restores pause without opening the manager");
            CheckAutomaticUpdateWindow();
        }
        finally { application.Shutdown(); }
    }

    private static void CheckNewModels()
    {
        CheckWindowTimeSources();
        var now = DateTimeOffset.Now;
        var phrases = new[] { "Таймер через одну минуту", "Таймер через два часа и тридцать пять минут", "Таймер через полторы минуты", "Таймер через полчаса", "Будильник на восемь тридцать", "Будильник на двадцать три часа сорок пять минут", "Timer for one hundred and twenty minutes", "Timer for two hours and thirty five minutes", "Alarm at eight thirty pm" };
        foreach (string phrase in phrases)
        {
            Check(ReminderParser.TryParse(phrase, now, out _), "word-number command parses: " + phrase);
            Check(Enumerable.Range(0, phrase.Length + 1).All(n => ReminderCommands.IsAllowedPrefix(phrase[..n])), "word-number command can be typed incrementally: " + phrase);
        }
        ReminderParser.TryParse(phrases[1], now, out var mixed);
        Check(mixed!.TimerDuration == TimeSpan.FromMinutes(155), "compound word numbers preserve the requested timer duration");
        ReminderParser.TryParse(phrases[^1], now, out var alarm);
        Check(alarm!.Due.LocalDateTime.Hour == 20 && alarm.Due.LocalDateTime.Minute == 30, "spoken alarm minutes and PM are interpreted together");
        Check(new[] { "timer for one banana", "таймер через двадцать кошек", "alarm at twenty five", "timer for ten five minutes" }.All(p => !ReminderParser.TryParse(p, now, out _)), "word numbers do not allow invalid grammar or clock times");
        var timer = new Reminder { Label = "Tea", Due = now.AddSeconds(-1), TimerDuration = TimeSpan.FromMinutes(3), RepeatSound = false };
        var snapshot = ReminderParser.TakeDue(new[] { timer }, now).Single();
        Check(snapshot.Label == "Tea" && snapshot.TimerDuration == timer.TimerDuration && !snapshot.RepeatSound, "delivery preserves timer name, original duration and sound choice");
        timer.RearmTimer(TimeSpan.FromMinutes(10), now, true);
        Check(!timer.Fired && timer.Due == now.AddMinutes(10) && timer.TimerDuration == TimeSpan.FromMinutes(3), "extending a timer preserves its original repeat duration");
        timer.RearmTimer(timer.TimerDuration.Value, now);
        Check(timer.Due == now.AddMinutes(3), "repeat uses the original timer duration");
        var restored = JsonSerializer.Deserialize<Reminder>(JsonSerializer.Serialize(timer))!;
        Check(restored.Label == "Tea" && restored.TimerDuration == timer.TimerDuration && !restored.RepeatSound && new Reminder().RepeatSound, "timer name, repeat duration and optional looping survive serialization");
        var settings = new Settings { HeightMode = "pixels", FixedPanelHeight = 720, PanelHeightPercent = 100, TimerVolume = 23, AlarmVolume = 81, IgnoreWindowAgeSeconds = true, ShowClockSeconds = true };
        Check(PanelSizing.Height(settings, 350, 1440, 1.5) == 480, "fixed height is specified in physical pixels at high DPI");
        settings.HeightMode = "percent";
        Check(PanelSizing.Height(settings, 350, 1440, 1.5) == 960, "100 percent height covers the entire monitor at high DPI");
        var persisted = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
        Check(persisted.TimerVolume == 23 && persisted.AlarmVolume == 81 && persisted.ShowClockSeconds && persisted.IgnoreWindowAgeSeconds && persisted.PanelHeightPercent == 100, "new independent volume, clock and height preferences persist");
        var entry = new WindowEntry(1, "Test", null, now.AddSeconds(-125), true);
        Check(WindowAge.Format(entry, now, false, true) == "00:02", "minute-only window uptime omits seconds");
        var uri = LaunchService.CreatePin("steam://rungameid/217490");
        Check(uri.LaunchPath == "steam://rungameid/217490" && uri.Executable is null, "direct protocol link creates a launcher without assuming an EXE");
    }

    private static void CheckNewInterface(MainWindow dock)
    {
        var original = Settings.Load();
        WithSettings(dock, dialog =>
        {
            var controls = SettingsControls(dialog).ToArray();
            T Control<T>(string id) where T : DependencyObject => controls.OfType<T>().Single(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) == id);
            Control<Slider>("TimerSoundVolume").Value = 23; Control<Slider>("AlarmSoundVolume").Value = 81; Pump(450);
            Check(Settings.Load().TimerVolume == 23 && Settings.Load().AlarmVolume == 81, "independent volume sliders preview and save their own values");
            Control<Slider>("TimerSoundVolume").Value = original.TimerVolume; Control<Slider>("AlarmSoundVolume").Value = original.AlarmVolume;
            Control<CheckBox>("ShowWindowAge").IsChecked = true; Control<CheckBox>("IgnoreWindowAgeSeconds").IsChecked = true;
            Check(Control<CheckBox>("IgnoreWindowAgeSeconds").Visibility == Visibility.Visible, "minute-only uptime option appears when uptime is enabled");
            var ageTimer = (DispatcherTimer)typeof(MainWindow).GetField("ageTimer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(dock)!;
            Check(ageTimer.Interval == TimeSpan.FromMinutes(1), "minute-only uptime switches its update timer to one minute");
            Control<CheckBox>("ShowWindowAge").IsChecked = false;
            Check(Control<CheckBox>("IgnoreWindowAgeSeconds").Visibility == Visibility.Collapsed, "minute-only option is hidden when uptime is disabled");
            Control<CheckBox>("IgnoreWindowAgeSeconds").IsChecked = original.IgnoreWindowAgeSeconds; Control<CheckBox>("ShowWindowAge").IsChecked = original.ShowWindowAge;
            Control<CheckBox>("ShowClock").IsChecked = true; Control<CheckBox>("ShowClockSeconds").IsChecked = true;
            Check(((TextBlock)dock.FindName("ClockTime")).Text.Count(c => c == ':') == 2, "clock seconds preview immediately");
            var mode = Control<ComboBox>("HeightMode"); Control<Slider>("FixedPanelHeight").Value = 640; mode.SelectedIndex = 1; Pump(100);
            double fixedHeight = dock.Height;
            Control<CheckBox>("ShowClock").IsChecked = false; Pump(100);
            Check(Math.Abs(dock.Height - fixedHeight) < 1, "fixed panel height stays unchanged when clock content changes");
            mode.SelectedIndex = 2; Control<Slider>("PanelHeightPercent").Value = 100; Pump(100);
            nint handle = new System.Windows.Interop.WindowInteropHelper(dock).Handle; Native.GetWindowRect(handle, out var bounds);
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(bounds.Left, bounds.Top));
            Check(bounds.Bottom - bounds.Top == screen.Bounds.Height, "fixed 100 percent panel fills the monitor in native coordinates");
            Control<Slider>("FixedPanelHeight").Value = original.FixedPanelHeight; Control<Slider>("PanelHeightPercent").Value = original.PanelHeightPercent;
            mode.SelectedIndex = original.HeightMode == "pixels" ? 1 : original.HeightMode == "percent" ? 2 : 0;
            Control<CheckBox>("ShowClockSeconds").IsChecked = original.ShowClockSeconds; Control<CheckBox>("ShowClock").IsChecked = original.ShowClock;
        });
        var tray = (ContextMenu)typeof(MainWindow).GetMethod("BuildTrayMenu", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(dock, null)!;
        Check(tray.Items.OfType<MenuItem>().Count() == 3 && tray.Items.OfType<MenuItem>().All(i => i.Icon is not null), "tray uses the styled WPF menu with only settings, position and exit actions");
        Check(((Button)dock.FindName("SettingsButton")).Content is TextBlock glyph && glyph.Text == "\uE713", "header uses a compact settings gear");
        CheckReminderCreation();
        original.Save();
        CheckAlertActions();
        CheckAudioPlayback();
        CheckHeightResizeAndUri();
        CheckExpiredCard();
        CheckFollowupFixes();
    }

    private static void CheckReminderCreation()
    {
        var settings = new Settings(); var dialog = new RemindersWindow(settings, () => { }); dialog.Show(); Pump(80);
        try
        {
            FindUi<Button>(dialog, "ReminderTab0").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
            FindUi<TextBox>(dialog, "NewTimerName").Text = "Tea";
            FindUi<CheckBox>(dialog, "NewTimerRepeatSound").IsChecked = false;
            FindUi<Button>(dialog, "AddTimer").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var timer = settings.Reminders.Single();
            Check(timer.Label == "Tea" && !timer.RepeatSound && timer.TimerDuration == TimeSpan.FromMinutes(20), "timer form creates a named timer with optional sound looping");
            FindUi<TextBox>(dialog, "ReminderName:" + timer.Id).Text = "Coffee"; Pump(400);
            Check(Settings.Load().Reminders.Single().Label == "Coffee", "editing a reminder name is saved immediately");
            var cancel = FindUi<Button>(dialog, "CancelReminder:" + timer.Id); cancel.ApplyTemplate();
            var path = (System.Windows.Shapes.Path)cancel.Content;
            Check(path.Width < cancel.Width && path.HorizontalAlignment == HorizontalAlignment.Center && cancel.Style == dialog.FindResource("OutlinedCloseButton"), "manager cancel glyph is inset and centered inside an outlined button");
            FindUi<Button>(dialog, "ReminderTab1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Pump(50);
            FindUi<TextBox>(dialog, "NewAlarmName").Text = "Wake up"; FindUi<Button>(dialog, "AddAlarm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(settings.Reminders.Last().Label == "Wake up", "alarm form accepts an optional name");
            FindUi<Button>(dialog, "ReminderTab2").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50);
            FindUi<TextBox>(dialog, "NewCommandName").Text = "Pasta"; FindUi<CheckBox>(dialog, "NewCommandRepeatSound").IsChecked = false;
            FindUi<CommandTextBox>(dialog, "ReminderPhrase").Text = "Таймер через одну минуту"; Pump(1750);
            Check(settings.Reminders.Count == 3 && settings.Reminders.Last().Label == "Pasta" && settings.Reminders.Last().TimerDuration == TimeSpan.FromMinutes(1) && !settings.Reminders.Last().RepeatSound, "a recognized word-number command creates a named timer automatically without Add");
            Check(!UiTree(dialog).OfType<Button>().Any(b => System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "AddReminderPhrase"), "command form contains no separate Add button");
        }
        finally { dialog.Close(); }
    }

    private static void CheckAlertActions()
    {
        var timer = new Reminder { Label = "Tea", Due = DateTimeOffset.Now.AddSeconds(-1), Fired = true, TimerDuration = TimeSpan.FromMinutes(3) };
        TimeSpan requested = default; bool preserve = false;
        void Reschedule(Reminder item, TimeSpan duration, bool keep) { requested = duration; preserve = keep; timer.RearmTimer(duration, DateTimeOffset.Now, keep); }
        var alert = new ReminderAlertWindow(new[] { timer }, new Settings(), Reschedule); alert.Show(); Pump(120);
        Check(alert.WindowStyle == WindowStyle.None && alert.AllowsTransparency && ((Border)alert.Content).CornerRadius.TopLeft == 24, "expiry notification uses a rounded glass dock surface");
        FindUi<Button>(alert, "ExtendTimer:" + timer.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(requested == TimeSpan.FromMinutes(10) && preserve && !timer.Fired && !alert.IsVisible, "notification extends its timer by ten minutes and dismisses it");
        alert = new ReminderAlertWindow(new[] { timer }, new Settings(), Reschedule); alert.Show(); Pump(80);
        FindUi<Button>(alert, "RepeatTimer:" + timer.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(requested == TimeSpan.FromMinutes(3) && !preserve && !alert.IsVisible, "notification repeats the timer using its original duration");
    }

    private static void CheckAudioPlayback()
    {
        var settings = new Settings { TimerSound = "chime", TimerVolume = 0 };
        var timer = new Reminder();
        using var audio = ReminderAudio.PlayNotifications(new[] { timer }, settings);
        var active = (IList)typeof(ReminderAudio).GetField("Active", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var playback = active[active.Count - 1]!;
        var player = (MediaPlayer)playback.GetType().GetField("Player")!.GetValue(playback)!;
        int endings = 0; player.MediaEnded += (_, _) => endings++;
        Pump(2900);
        Check(endings >= 2 && player.Volume == 0, "muted timer audio actually repeats after MediaEnded");
        ReminderAudio.UpdateVolume("timer", 0); // Keep automated checks silent.
        audio.Acknowledge(timer.Id); int stopped = endings; Pump(1100);
        Check(endings == stopped && !active.Contains(playback), "acknowledging a timer stops and disposes its looping playback");
        ReminderAudio.Preview("chime", 0, "alarm");
        playback = active[active.Count - 1]!; player = (MediaPlayer)playback.GetType().GetField("Player")!.GetValue(playback)!;
        Check(player.Volume == 0, "sound preview starts at the selected volume");
        player.Pause(); ReminderAudio.UpdateVolume("alarm", 34);
        Check(Math.Abs(player.Volume - .34) < .001, "changing the volume updates an already open preview player");
        ReminderAudio.StopPreview();
    }

    private static void CheckExpiredCard()
    {
        var previous = Settings.Load();
        try
        {
            new Settings { Reminders = { new Reminder { Label = "Expired", Due = DateTimeOffset.Now.AddMinutes(-1), Fired = true } } }.Save();
            var dock = new MainWindow(Array.Empty<string>()); dock.Show(); Pump(150);
            bool opened = false;
            var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            watcher.Tick += (_, _) => { var window = Application.Current.Windows.OfType<RemindersWindow>().FirstOrDefault(); if (window is not null) { opened = true; watcher.Stop(); window.Close(); } };
            watcher.Start();
            try { UiTree(dock).OfType<DockReminderCard>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { watcher.Stop(); dock.Close(); }
            Check(opened, "clicking an expired dock timer opens its manager without invalid RoutedEventArgs");
        }
        finally { previous.Save(); }
    }

    private static void CheckHeightResizeAndUri()
    {
        var previous = Settings.Load();
        try
        {
            new Settings { X = 40, Y = 30, HeightMode = "pixels", FixedPanelHeight = 400 }.Save();
            var dock = new MainWindow(Array.Empty<string>()); dock.Show(); Pump(200);
            try
            {
                var grip = (Border)dock.FindName("HeightGrip"); var start = grip.PointToScreen(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
                SetCursorPos((int)start.X, (int)start.Y);
                SendInput(1, new[] { new Input { MouseFlags = 2 } }, System.Runtime.InteropServices.Marshal.SizeOf<Input>()); Pump(60);
                SetCursorPos((int)start.X, (int)start.Y + 80); Pump(120);
                SendInput(1, new[] { new Input { MouseFlags = 4 } }, System.Runtime.InteropServices.Marshal.SizeOf<Input>()); Pump(100);
                Check(Math.Abs(Settings.Load().FixedPanelHeight - 480) < 3, "dragging the bottom handle changes and saves physical panel height");
            }
            finally { dock.Close(); }
            var fresh = new MainWindow(Array.Empty<string>()); fresh.Show(); Pump(150);
            try
            {
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(fresh).Handle, out var bounds);
                Check(Math.Abs(bounds.Bottom - bounds.Top - 480) < 3, "a fresh dock restores the manually resized fixed height");
            }
            finally { fresh.Close(); }
            var shortcut = new AddShortcutWindow(); Exception? failure = null;
            var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            watcher.Tick += (_, _) => { watcher.Stop(); try { FindUi<TextBox>(shortcut, "ShortcutTarget").Text = "steam://rungameid/217490"; FindUi<Button>(shortcut, "AddShortcutConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); } catch (Exception e) { failure = e; shortcut.Close(); } };
            watcher.Start(); shortcut.ShowDialog(); watcher.Stop(); if (failure is not null) throw failure;
            Check(shortcut.Shortcut?.LaunchPath == "steam://rungameid/217490", "Add shortcut modal accepts a protocol link without opening its application");
        }
        finally { previous.Save(); }
    }

    private static void CheckFollowupFixes()
    {
        var previous = Settings.Load();
        try
        {
            var formSettings = new Settings(); var form = new RemindersWindow(formSettings, () => { }); form.Show(); Pump(80);
            try
            {
                Check(form.Height == Math.Min(780, SystemParameters.WorkArea.Height - 40), "reminder creation uses the increased available height");
                FindUi<Button>(form, "ReminderTab2").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
                var input = FindUi<CommandTextBox>(form, "ReminderPhrase"); input.Text = "Таймер через одну минуту.";
                Check(input.Text == "Таймер через одну минуту", "command removes trailing punctuation instead of rejecting its valid text"); input.Clear();
                string pasted = "«Timer for 0.5 minutes.»\r\n";
                var paste = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, pasted), false, DataFormats.UnicodeText) { RoutedEvent = DataObject.PastingEvent };
                input.RaiseEvent(paste);
                Check(input.Text.Trim() == "Timer for 0.5 minutes" && ReminderParser.TryParse(input.Text, DateTimeOffset.Now, out _), "pasting cleans quotes, punctuation and line endings while preserving decimal duration"); input.Clear();
                Check(CommandTextBox.Clean("Alarm at 8:30!") == "Alarm at 8:30", "command cleanup preserves the clock separator");
            }
            finally { form.Close(); }
            var item = new Reminder { Due = DateTimeOffset.Now.AddHours(1) };
            var config = new Settings { ShowClock = true, Reminders = { item } }; config.Save();
            var dock = new MainWindow(Array.Empty<string>()); dock.Show(); Pump(200);
            try
            {
                var clock = (Button)dock.FindName("ClockPanel"); double before = clock.PointToScreen(new Point()).Y;
                FindUi<Button>(dock, "DockCancelReminder:" + item.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
                double immediate = clock.PointToScreen(new Point()).Y; Pump(2300); double settled = clock.PointToScreen(new Point()).Y;
                Check(Math.Abs(immediate - settled) < 1 && Math.Abs(before - settled) < 1, "removing the last dock timer keeps the clock at its top-aligned position immediately");
                var row = ((StackPanel)dock.FindName("Entries")).Children.OfType<Button>().First();
                row.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
                var scale = ((TransformGroup)row.RenderTransform).Children.OfType<ScaleTransform>().Single();
                Check(!scale.HasAnimatedProperties, "hovering a named window row does not animate and rerasterize its text");
                var rows = ((StackPanel)dock.FindName("Entries")).Children.OfType<Button>().Take(2).ToArray();
                var flags = BindingFlags.NonPublic | BindingFlags.Instance; var type = typeof(MainWindow);
                var key = type.GetField("rowDragKey", flags)!; var current = type.GetField("gapTarget", flags)!;
                var queue = type.GetMethod("QueueGap", flags)!; var place = type.GetMethod("PlaceGap", flags)!;
                key.SetValue(dock, ((DockEntry)rows[0].Tag).Key);
                try
                {
                    place.Invoke(dock, new object[] { rows[0], false, false }); queue.Invoke(dock, new object[] { rows[1], false, false }); Pump(65);
                    Check(ReferenceEquals(current.GetValue(dock), rows[0]), "quick movement does not immediately rebuild the insertion gap");
                    queue.Invoke(dock, new object[] { rows[0], false, false }); Pump(180);
                    Check(ReferenceEquals(current.GetValue(dock), rows[0]), "returning to the current slot cancels a pending rearrangement");
                    queue.Invoke(dock, new object[] { rows[1], false, false }); Pump(180);
                    Check(ReferenceEquals(current.GetValue(dock), rows[1]), "a stable target opens its insertion gap after the short delay");
                }
                finally { type.GetMethod("ClearInsertion", flags)!.Invoke(dock, null); ((StackPanel)dock.FindName("Entries")).Children.Remove((UIElement)type.GetField("rowGap", flags)!.GetValue(dock)!); key.SetValue(dock, null); }
            }
            finally { dock.Close(); }
            var alert = new ReminderAlertWindow(new[] { item }) { Topmost = true }; alert.Show(); Pump(80);
            try
            {
                var text = UiTree(alert).OfType<TextBlock>().First(); var button = UiTree(alert).OfType<Button>().First();
                Check(ReminderAlertWindow.CanDragFrom(text) && !ReminderAlertWindow.CanDragFrom(button) && !ReminderAlertWindow.CanDragFrom(new TextBox()), "alert content can initiate dragging while buttons and edit fields remain interactive");
                var label = UiTree(alert).OfType<TextBlock>().First(t => t.Text == item.Name);
                var start = label.PointToScreen(new Point(8, label.ActualHeight / 2));
                nint handle = new System.Windows.Interop.WindowInteropHelper(alert).Handle; Native.GetWindowRect(handle, out var before);
                int downs = 0; string origin = "";
                alert.PreviewMouseLeftButtonDown += (_, e) => { downs++; origin = e.OriginalSource.GetType().Name; };
                var hit = Native.WindowFromPoint(new Native.Point { X = (int)start.X, Y = (int)start.Y });
                SetCursorPos((int)start.X, (int)start.Y); SendInput(1, new[] { new Input { MouseFlags = 2 } }, System.Runtime.InteropServices.Marshal.SizeOf<Input>());
                var driver = new System.Threading.Thread(() => { Native.SetThreadDpiAwarenessContext(-4); System.Threading.Thread.Sleep(100); for (int n = 1; n <= 8; n++) { SetCursorPos((int)start.X + n * 10, (int)start.Y + n * 4); System.Threading.Thread.Sleep(35); } SendInput(1, new[] { new Input { MouseFlags = 4 } }, System.Runtime.InteropServices.Marshal.SizeOf<Input>()); }) { IsBackground = true };
                driver.Start(); Pump(700); driver.Join(1000); Native.GetWindowRect(handle, out var after);
                Check(Math.Abs(after.Left - before.Left - 80) < 3 && Math.Abs(after.Top - before.Top - 32) < 3, $"physical dragging by a reminder label moves the entire glass notification (delta {after.Left - before.Left}, {after.Top - before.Top}; down {downs} {origin}, hit={hit == handle}, start={start})");
            }
            finally { alert.Close(); }
            bool restart = false; var preferences = new SettingsWindow(new Settings(), () => { }, restart: () => restart = true); preferences.Show(); Pump(50);
            var language = SettingsControls(preferences).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) == "Language");
            var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            watcher.Tick += (_, _) => { var prompt = Application.Current.Windows.OfType<LanguageRestartWindow>().FirstOrDefault(); if (prompt is null) return; watcher.Stop(); FindUi<Button>(prompt, "RestartForLanguage").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            try
            {
                watcher.Start(); language.SelectedIndex = L.Language == "ru" ? 1 : 0; Pump(100);
                Check(restart && System.IO.File.ReadAllText(System.IO.Path.Combine(Log.DirectoryPath, "language.ini")) == (L.Language == "ru" ? "en" : "ru"), "language selection saves its choice and offers an immediate modal restart");
            }
            finally { watcher.Stop(); preferences.Close(); System.IO.File.WriteAllText(System.IO.Path.Combine(Log.DirectoryPath, "language.ini"), L.Language); }
        }
        finally { previous.Save(); }
    }
}
