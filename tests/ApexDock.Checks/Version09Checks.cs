using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ApexDock;

internal static partial class Program
{
    private static void AwaitUi(Task task) { var limit = System.Diagnostics.Stopwatch.StartNew(); while (!task.IsCompleted && limit.ElapsedMilliseconds < 10000) Pump(20); if (!task.IsCompleted) throw new Exception("UI task did not finish."); task.GetAwaiter().GetResult(); }
    private static void CheckVersion09Ui()
    {
        var previous = Settings.Load(); var config = new Settings { ShowClock = true, HeightMode = "pixels", FixedPanelHeight = 900 };
        config.Save(); var dock = new MainWindow(Array.Empty<string>()); dock.Show(); Pump(150);
        try
        {
            var gap = new Border { MinHeight = 12 }; var a = new Border { Height = 40 }; var b = new Border { Height = 60 };
            var column = new DockColumnPanel { FillHeight = 400, StretchElement = gap }; column.Children.Add(a); column.Children.Add(gap); column.Children.Add(b); column.Measure(new Size(200, double.PositiveInfinity)); column.Arrange(new Rect(0, 0, 200, 400));
            Check(column.NaturalHeight == 112 && Math.Abs(gap.ActualHeight - 300) < 1 && b.TranslatePoint(new Point(), column).Y == 340, "flexible space fills exactly the spare column height between two blocks");
            column.FillHeight = 80; column.Measure(new Size(200, double.PositiveInfinity)); column.Arrange(new Rect(0, 0, 200, column.DesiredSize.Height));
            Check(gap.ActualHeight == 12 && column.DesiredSize.Height == 112, "flexible space shrinks to its minimum when content needs scrolling");
            WithSettings(dock, dialog =>
            {
                SettingsNav(dialog).SelectedIndex = 3; Pump(50);
                FindUi<CheckBox>(dialog, "FlexibleSpacer").IsChecked = true; Pump(60);
                var source = FindUi<Border>(dialog, "LayoutSection:clock"); var target = FindUi<Border>(dialog, "LayoutSection:pinned");
                DragRow(source, target); Pump(450);
                var saved = Settings.Load();
                Check(saved.FlexibleSpacer && saved.SectionOrder[0] == "clock" && saved.SectionOrder.Contains("spacer"), "real settings drag changes and saves block order including flexible space");
                Check(((FrameworkElement)dock.FindName("FlexibleGap")).Visibility == Visibility.Visible, "enabling flexible space previews its block in the dock");
                SettingsNav(dialog).SelectedIndex = 7; Pump(50);
                Check(UiTree(dialog).OfType<TextBlock>().Any(t => t.Text.Contains("Tor-del") && t.Text.Contains("Codex")) && UiTree(dialog).OfType<TextBlock>().Any(t => t.Text.Contains(AppInfo.Version.ToString(3))), "About identifies the author, Codex support and actual assembly version");
                Check(FindUi<Button>(dialog, "CheckForUpdates").IsEnabled && FindUi<Button>(dialog, "ResetAllSettings").IsEnabled, "About exposes update checking and complete reset actions");
            });
            CheckClockGestures(dock);
            CheckUpdateDialogs();
            CheckAppbar(dock);
        }
        finally { dock.Close(); previous.Save(); }
    }
    private static void CheckClockGestures(MainWindow dock)
    {
        var clock = (Button)dock.FindName("ClockPanel"); clock.BringIntoView(); Pump(80);
        int before = Settings.Load().Reminders.Count; Exception? failure = null; bool quickSeen = false;
        var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        watcher.Tick += (_, _) =>
        {
            var quick = Application.Current.Windows.OfType<QuickCommandWindow>().FirstOrDefault(); if (quick is null) return; watcher.Stop();
            try
            {
                quickSeen = true; var input = FindUi<CommandTextBox>(quick, "QuickReminderPhrase");
                Check(quick.Topmost && input.IsKeyboardFocused && !Native.IsWindowEnabled(new System.Windows.Interop.WindowInteropHelper(dock).Handle), $"double click opens a focused topmost modal quick command (focus={input.IsKeyboardFocused})");
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(quick).Handle, out var bounds); var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(dock).Handle).WorkingArea;
                Check(Math.Abs((bounds.Left + bounds.Right) / 2 - (screen.Left + screen.Right) / 2) < 3 && Math.Abs((bounds.Top + bounds.Bottom) / 2 - (screen.Top + screen.Bottom) / 2) < 3, "quick command is centered on the dock monitor");
                input.Text = "Таймер через одну минуту."; Pump(1700);
                var saved = Settings.Load();
                Check(!quick.IsVisible && saved.Reminders.Count == before + 1 && saved.Reminders.Last().Label == L.T("Через 1 мин", "In 1 min"), $"quick command creates and names a timer automatically and closes (visible={quick.IsVisible}, count={saved.Reminders.Count}, before={before}, name={saved.Reminders.LastOrDefault()?.Label})");
            }
            catch (Exception error) { failure = error; }
            finally { if (quick.IsVisible) quick.Close(); }
        };
        watcher.Start(); ClockMouseClick(clock, true); watcher.Stop(); if (failure is not null) throw failure; Check(quickSeen, "physical clock double click reaches quick command instead of the full manager");
        Pump(System.Windows.Forms.SystemInformation.DoubleClickTime + 80);
        bool cancelled = false;
        watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        watcher.Tick += (_, _) => { var quick = Application.Current.Windows.OfType<QuickCommandWindow>().FirstOrDefault(); if (quick is null) return; watcher.Stop(); quick.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(quick)!, Environment.TickCount, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); cancelled = !quick.IsVisible; };
        watcher.Start(); ClockMouseClick(clock, true); watcher.Stop(); Check(cancelled && Settings.Load().Reminders.Count == before + 1, "Escape dismisses the quick command without creating an event");
        Pump(System.Windows.Forms.SystemInformation.DoubleClickTime + 80);
        bool commandFocused = false;
        watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        watcher.Tick += (_, _) => { var manager = Application.Current.Windows.OfType<RemindersWindow>().FirstOrDefault(); if (manager is null) return; watcher.Stop(); commandFocused = FindUi<CommandTextBox>(manager, "ReminderPhrase").IsKeyboardFocused; manager.Close(); };
        watcher.Start(); ClockMouseClick(clock, false); watcher.Stop(); Check(commandFocused, "single clock click opens the full manager on Command with its input focused");
    }
    private static void ClockMouseClick(Button clock, bool twice)
    {
        clock.BringIntoView(); Pump(50); var point = clock.PointToScreen(new Point(clock.ActualWidth / 2, clock.ActualHeight / 2)); SetCursorPos((int)point.X, (int)point.Y);
        SendInput(2, new[] { new Input { MouseFlags = 2 }, new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>()); Pump(70);
        if (twice) SendInput(2, new[] { new Input { MouseFlags = 2 }, new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>());
        Pump(System.Windows.Forms.SystemInformation.DoubleClickTime + 250);
    }
    private static void CheckUpdateDialogs()
    {
        var data = new Settings(); bool eligible = false; Window? owner = null; var transport = new TestHttp();
        using var controller = new UpdateController(data, () => eligible ? owner : null, new UpdateService(transport));
        var preferences = new SettingsWindow(data, () => { }, updates: controller); owner = preferences; preferences.Show(); Pump(50);
        try
        {
            nint foreground = Native.GetForegroundWindow(); AwaitUi(controller.CheckAsync(false));
            Check(!Application.Current.Windows.OfType<UpdateWindow>().Any() && Native.GetForegroundWindow() == foreground, "an unavailable owner defers the update without showing or focusing a window");
            eligible = true; WithUpdateDialog(() => controller.TryPresent(), dialog => FindUi<Button>(dialog, "UpdateSkip").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            Check(data.SkippedReleaseTag == "v2.0.0" && Settings.Load().SkippedReleaseTag == "v2.0.0", "deferred update can be shown later and skipped persistently");
            AwaitUi(controller.CheckAsync(false)); Check(!Application.Current.Windows.OfType<UpdateWindow>().Any(), "automatic checking suppresses only the saved skipped tag");
            bool manual = false; WithUpdateDialog(() => AwaitUi(controller.CheckAsync(true)), dialog => { manual = true; FindUi<Button>(dialog, "UpdateLater").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }); Check(manual, "manual checking still shows a skipped release");
            var release = UpdateService.Parse(System.Text.Encoding.UTF8.GetBytes(ReleaseJson()), new Version(1, 0, 0))!;
            bool failedDownloadOpen = false;
            WithUpdateDialog(() => new UpdateWindow(release, () => { }, (_, _) => false) { Owner = preferences }.ShowDialog(), dialog =>
            {
                FindUi<Button>(dialog, "UpdateDownload").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); failedDownloadOpen = dialog.IsVisible;
                FindUi<Button>(dialog, "UpdateLater").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Check(failedDownloadOpen, "a failed browser download launch leaves the update dialog open");
            var foregroundWindow = new Window { Title = "APEX update focus fixture", Width = 180, Height = 100, Left = 900, Top = 400 }; foregroundWindow.Show(); foregroundWindow.Activate(); Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(foregroundWindow).Handle); Pump(80);
            try
            {
                nint active = Native.GetForegroundWindow(); data.SkippedReleaseTag = null; bool untouched = false;
                WithUpdateDialog(() => AwaitUi(controller.CheckAsync(false)), dialog => { untouched = Native.GetForegroundWindow() == active; FindUi<Button>(dialog, "UpdateLater").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); });
                Check(untouched && Native.GetForegroundWindow() == active, "automatic update on an inactive owner does not steal foreground focus");
            }
            finally { foregroundWindow.Close(); }
            transport.Response = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            bool current = false; var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            timer.Tick += (_, _) => { var notice = Application.Current.Windows.OfType<NoticeWindow>().FirstOrDefault(); if (notice is null) return; timer.Stop(); current = true; FindUi<Button>(notice, "DismissNotice").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            timer.Start(); AwaitUi(controller.CheckAsync(true)); timer.Stop(); Check(current, "manual no-update result shows a themed status notice");
            eligible = false; transport.Response = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)); AwaitUi(controller.CheckAsync(true)); eligible = true; controller.TryPresent();
            Check(!Application.Current.Windows.OfType<NoticeWindow>().Any(), "manual errors are discarded rather than deferred when the owner is unavailable");
            transport.Response = async token => { await Task.Delay(System.Threading.Timeout.Infinite, token); return JsonResponse("{}"); };
            var pending = controller.CheckAsync(true); Pump(30); controller.Dispose(); AwaitUi(pending);
            Check(!Application.Current.Windows.OfType<NoticeWindow>().Any() && !Application.Current.Windows.OfType<UpdateWindow>().Any(), "disposing the update controller cancels a pending request without showing a result");
        }
        finally { preferences.Close(); }
    }
    private static void WithUpdateDialog(Action start, Action<UpdateWindow> action)
    {
        Exception? failure = null; bool seen = false; var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) => { var dialog = Application.Current.Windows.OfType<UpdateWindow>().FirstOrDefault(); if (dialog is null) return; timer.Stop(); seen = true; try { action(dialog); } catch (Exception error) { failure = error; } finally { if (dialog.IsVisible) dialog.Close(); } };
        timer.Start(); start(); timer.Stop(); if (failure is not null) throw failure; Check(seen, "one shared themed update dialog is presented");
    }
    private static void CheckAppbar(MainWindow dock)
    {
        var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(dock).Handle); var before = AppBarReservation.WorkArea(screen);
        var flags = BindingFlags.NonPublic | BindingFlags.Instance; var settings = (Settings)typeof(MainWindow).GetField("settings", flags)!.GetValue(dock)!; var position = typeof(MainWindow).GetMethod("Position", flags)!;
        settings.ReserveScreenEdge = true;
        try
        {
            position.Invoke(dock, new object[] { before.Left, before.Top + 30 }); Pump(200);
            var area = AppBarReservation.WorkArea(screen); Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(dock).Handle, out var bounds);
            Check(area.Left >= before.Left + bounds.Right - bounds.Left - 2 && area.Right == before.Right, "left-edge AppBar reserves the dock width in the monitor working area");
            using (var inventory = new WindowsService(Dispatcher.CurrentDispatcher))
            {
                var target = inventory.Enumerate().First(w => w.Title == "APEX test window A" && DockModel.SameExecutable(w.Executable, Environment.ProcessPath));
                WindowActions.Send(WindowActions.Capture(target.Handle), WindowActions.Maximize); Pump(180); Native.GetWindowRect(target.Handle, out var maximized);
                Check(Native.IsZoomed(target.Handle) && maximized.Left >= area.Left - 16 && maximized.Right <= area.Right + 16, "a real maximized application window avoids the reserved dock strip");
                WindowActions.Send(WindowActions.Capture(target.Handle), WindowActions.Restore); Pump(80);
            }
            position.Invoke(dock, new object[] { before.Right - (bounds.Right - bounds.Left), before.Top + 30 }); Pump(200);
            area = AppBarReservation.WorkArea(screen);
            Check(area.Right <= before.Right - (bounds.Right - bounds.Left) + 2 && area.Left == before.Left, "moving to the right edge transfers the reservation and releases the left side");
            position.Invoke(dock, new object[] { before.Left + before.Width / 3, before.Top + 30 }); Pump(150);
            Check(AppBarReservation.WorkArea(screen) == before, "dragging away from the edge restores the monitor working area");
            position.Invoke(dock, new object[] { before.Left, before.Top + 30 }); Pump(150);
        }
        finally { settings.ReserveScreenEdge = false; position.Invoke(dock, new object[] { before.Left + 40, before.Top + 30 }); Pump(150); }
        Check(AppBarReservation.WorkArea(screen) == before, "disabling edge reservation releases all reserved screen space");
    }
}
