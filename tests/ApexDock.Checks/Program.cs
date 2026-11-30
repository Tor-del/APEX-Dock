using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ApexDock;

internal static partial class Program
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CommandLineToArgvW(string text, out int count);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint pointer);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint processId);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public int X;
        [FieldOffset(12)] public int Y;
        [FieldOffset(20)] public uint MouseFlags;
    }
    private static int passed;
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL: " + name);
        Console.WriteLine("PASS: " + name); passed++;
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // Checks must never read or write the user's real dock data by default.
        if (Environment.GetEnvironmentVariable("APEX_DOCK_DATA_DIR") is not string profile || !Path.IsPathFullyQualified(profile))
        {
            profile = Path.Combine(Path.GetTempPath(), "ApexDockChecks-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("APEX_DOCK_DATA_DIR", profile);
        }
        Directory.CreateDirectory(profile);
        if (!File.Exists(Path.Combine(profile, "settings.json"))) File.WriteAllText(Path.Combine(profile, "settings.json"), "{}");
        if (args.Length == 2 && args[0] == "--update-preview") { PreviewAutomaticUpdate(Path.GetFullPath(args[1])); return 0; }
        if (args.Length == 1 && args[0] == "--download-update-fixture")
        {
            using var service = new UpdateService();
            var release = service.CheckAsync(new Version(0, 0, 0), CancellationToken.None).GetAwaiter().GetResult().Release ?? throw new Exception("No published release found.");
            using var installer = new UpdateInstaller();
            using var prepared = installer.DownloadAsync(release, new DownloadProgress(), CancellationToken.None).GetAwaiter().GetResult();
            Check(File.Exists(prepared.InstallerPath), "real GitHub release download follows redirects and passes SHA-256 verification: " + release.Tag);
            return 0;
        }
        if (args.Length == 4 && args[0] == "--update-handoff-fixture")
        {
            string stage = Path.Combine(Path.GetTempPath(), "ApexDock-Update-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage);
            string setup = Path.Combine(stage, "setup.exe"); File.Copy(Path.GetFullPath(args[1]), setup);
            using var prepared = new PreparedUpdate(stage, setup, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(setup))));
            prepared.StartAsync(Path.GetFullPath(args[2]), "ru").GetAwaiter().GetResult();
            File.WriteAllText(Path.GetFullPath(args[3]), stage);
            return 0;
        }
        if (args.Contains("--ci"))
        {
            try { CheckRemindersAndSorting(); CheckPauseRepeatAndGrammar(); CheckSoundsAndRelativeCommands(); CheckNewModels(); CheckUpdateProtocol().GetAwaiter().GetResult(); CheckAutomaticUpdateDownload().GetAwaiter().GetResult(); CheckDockTimerActions(); Console.WriteLine($"All {passed} CI checks passed."); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
        if (args.Contains("--layout-ui") || args.Contains("--v09-ui") || args.Contains("--glass-ui"))
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ApexDock;component/GlassTheme.xaml") });
            using var helper = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "--windows", Environment.ProcessId.ToString() }, UseShellExecute = false })!;
            try { Pump(500); if (args.Contains("--v09-ui")) CheckVersion09Ui(); else if (args.Contains("--glass-ui")) { var dock = new MainWindow(Array.Empty<string>()); try { dock.Show(); Pump(200); CheckGlass(dock); } finally { dock.Close(); } } else CheckConfigurableLayout(); Console.WriteLine($"All {passed} targeted UI checks passed."); return 0; }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally { if (!helper.HasExited) { helper.Kill(); helper.WaitForExit(); } application.Shutdown(); }
        }
        if (args.Length > 1 && args[0] == "--preview")
        {
            string output = Path.GetFullPath(args[1]); Directory.CreateDirectory(output);
            Environment.SetEnvironmentVariable("APEX_DOCK_DATA_DIR", Path.Combine(output, "PreviewData"));
            var app = new Application(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ApexDock;component/GlassTheme.xaml") });
            void Capture(Window window, string file)
            {
                var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bitmap.Render(window);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap)); using var stream = File.Create(Path.Combine(output, file)); encoder.Save(stream);
            }
            foreach (string language in new[] { "ru", "en" }) foreach (string theme in new[] { "dark", "light" })
            {
                L.SetLanguage(language); var settings = new Settings { Theme = theme, UseSystemAccent = false }; Appearance.Apply(settings);
                var dialog = new SettingsWindow(settings, () => Appearance.Apply(settings)); dialog.Show(); Pump(150);
                var nav = SettingsNav(dialog); for (int i = 0; i < nav.Items.Count; i++) { nav.SelectedIndex = i; Pump(80); Capture(dialog, $"settings-{language}-{theme}-{i}.png"); } dialog.Close();
                var colors = new AccentColorDialog(Appearance.Accent, _ => { }); colors.Show(); Pump(200); Capture(colors, $"color-dialog-{language}-{theme}.png"); colors.Close();
                var paused = new Reminder { Label = L.T("Чай", "Tea"), Due = DateTimeOffset.Now.AddMinutes(20), TimerDuration = TimeSpan.FromMinutes(20) }; paused.Pause(DateTimeOffset.Now); settings.Reminders.Add(paused);
                var weekly = new Reminder { Label = L.T("Проснуться", "Wake up"), Kind = "alarm", Due = DateTimeOffset.Now.AddHours(8) }; weekly.SetRepeatDays(42, DateTimeOffset.Now); settings.Reminders.Add(weekly);
                var reminders = new RemindersWindow(settings, () => { }); reminders.Show(); Pump(150);
                for (int i = 0; i < 3; i++) { FindUi<Button>(reminders, "ReminderTab" + i).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(80); Capture(reminders, $"reminders-{language}-{theme}-{i}.png"); }
                reminders.Close();
                var alert = new ReminderAlertWindow(new[] { paused, weekly }, settings, (_, _, _) => { }) { Topmost = true }; alert.Show(); alert.Activate(); Pump(350); Capture(alert, $"alert-{language}-{theme}.png");
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(alert).Handle, out var alertBounds);
                using (var screenshot = new System.Drawing.Bitmap(alertBounds.Right - alertBounds.Left, alertBounds.Bottom - alertBounds.Top))
                { using var graphics = System.Drawing.Graphics.FromImage(screenshot); graphics.CopyFromScreen(alertBounds.Left, alertBounds.Top, 0, 0, screenshot.Size); screenshot.Save(Path.Combine(output, $"alert-screen-{language}-{theme}.png")); }
                alert.Close();
                var update = new UpdateWindow(new ReleaseUpdate("v2.0.0", new Version(2, 0, 0), new Uri(AppInfo.Repository + "/releases/download/v2.0.0/ApexDock-Setup-2.0.0-x64.exe"), new Uri(AppInfo.Repository + "/releases/tag/v2.0.0")), () => { }, (_, _) => false); update.Show(); Pump(100); Capture(update, $"update-{language}-{theme}.png"); update.Close();
                var quick = new QuickCommandWindow(settings, () => { }); quick.Show(); Pump(200); Capture(quick, $"quick-{language}-{theme}.png");
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(quick).Handle, out var quickBounds);
                using (var screenshot = new System.Drawing.Bitmap(quickBounds.Right - quickBounds.Left, quickBounds.Bottom - quickBounds.Top))
                { using var graphics = System.Drawing.Graphics.FromImage(screenshot); graphics.CopyFromScreen(quickBounds.Left, quickBounds.Top, 0, 0, screenshot.Size); screenshot.Save(Path.Combine(output, $"quick-screen-{language}-{theme}.png")); }
                quick.Close();
                using var tray = TrayGlyph.Create(theme == "light"); using var trayBitmap = tray.ToBitmap(); trayBitmap.Save(Path.Combine(output, $"tray-{theme}.png"));
            }
            return 0;
        }
        if (args.Length > 0 && args[0] == "--record")
        {
            File.WriteAllText(args[1], JsonSerializer.Serialize(args.Skip(2).ToArray())); return 0;
        }
        if (args.Length > 0 && args[0] == "--windows")
        {
            var app = new Application();
            var a = new Window { Title = "APEX test window A", Width = 200, Height = 100, Left = 200, Top = 200 };
            var b = new Window { Title = "APEX test window B", Width = 200, Height = 100, Left = 420, Top = 200 };
            var c = new Window { Title = "APEX drag fixture", Width = 200, Height = 100, Left = 650, Top = 200 };
            var foregroundPermission = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(75) };
            if (args.Length > 1 && uint.TryParse(args[1], out uint driver))
            {
                foregroundPermission.Tick += (_, _) => AllowSetForegroundWindow(driver);
                foregroundPermission.Start();
            }
            a.Show(); b.Show(); c.Show(); app.Run(); return 0;
        }
        if (args.Length > 0 && args[0] == "--age-window")
        {
            var app = new Application();
            app.Run(new Window { Title = "APEX age fixture", Width = 220, Height = 100, Left = 850, Top = 400 }); return 0;
        }
        if (args.Length > 0 && args[0] == "--kill-fixture")
        {
            var app = new Application();
            new Window { Title = "APEX kill fixture A", Width = 200, Height = 100 }.Show();
            new Window { Title = "APEX kill fixture B", Width = 200, Height = 100 }.Show();
            app.Run(); return 0;
        }

        try
        {
            string exe = Environment.ProcessPath!;
            var pin = new Pin("a", "Test", exe, exe);
            var w1 = new WindowEntry(11, "First", exe);
            var w2 = new WindowEntry(12, "Second", exe);
            var previous = new Dictionary<string, nint>();
            var items = DockModel.Compose(new[] { pin }, new[] { w1, w2 }, previous);
            Check(items.Count == 2 && items[0].Window == w1 && items[1].Window == w2, "one window replaces pin; second stays ungrouped");
            previous[pin.Id] = w1.Handle;
            items = DockModel.Compose(new[] { pin }, new[] { w2, w1 }, previous);
            Check(items[0].Window == w1, "substitution remains stable after Z-order changes");
            items = DockModel.Compose(new[] { pin }, new[] { w2 }, previous);
            Check(items.Count == 1 && items[0].Window == w2, "remaining window takes over after close");
            items = DockModel.Compose(new[] { pin }, Array.Empty<WindowEntry>(), previous);
            Check(items.Count == 1 && items[0].Window is null && items[0].Pin == pin, "shortcut returns after all windows close");
            var unknown = new WindowEntry(13, "Unknown", null);
            items = DockModel.Compose(new[] { pin }, new[] { unknown }, previous);
            Check(items.Count == 2 && items[0].Window is null && items[1].Window == unknown, "unknown EXE does not guess a match");
            items = DockModel.Compose(new[] { pin, pin with { Id = "b" } }, new[] { w1 }, previous);
            Check(items.Count == 2 && items.Count(i => i.Window is not null) == 1, "duplicate pins never duplicate a window");
            Check(DockModel.SameExecutable(exe, exe.ToUpperInvariant()) && !DockModel.SameExecutable(exe, Path.Combine(Path.GetDirectoryName(exe)!, "other.exe")), "full executable path comparison");
            Check(new Settings().AlwaysOnTop, "always-on-top is enabled by default");
            CheckRemindersAndSorting();
            CheckPauseRepeatAndGrammar();
            CheckSoundsAndRelativeCommands();
            CheckNewModels();
            CheckUpdateProtocol().GetAwaiter().GetResult();
            var ageFixture = new WindowEntry(77, "Age", exe, DateTimeOffset.UtcNow - TimeSpan.FromSeconds(125), true);
            Check(WindowAge.Format(ageFixture, ageFixture.StartedAt!.Value + TimeSpan.FromSeconds(125)) == "00:02:05", "elapsed window age is calculated from its timestamp");
            Check(WindowAge.Format(ageFixture, ageFixture.StartedAt!.Value - TimeSpan.FromSeconds(10)) == "00:00:00", "elapsed time never becomes negative");
            CheckStartupRegistration();
            CheckTaskbarImport();

            var values = new[] { "", "a b", "Пример файла.txt", "C:\\folder with space\\", "a\"b", "\\\\server\\share\\x.txt", "a\\\"b" };
            nint argv = CommandLineToArgvW("app.exe " + string.Join(" ", values.Select(CommandLine.Quote)), out int count);
            try
            {
                var roundtrip = Enumerable.Range(1, count - 1).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * nint.Size))).ToArray();
                Check(values.SequenceEqual(roundtrip), "file argument quoting round-trips through Windows parser");
            }
            finally { LocalFree(argv); }

            string directory = Path.Combine(Path.GetTempPath(), "ApexDockChecks-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string resultPath = Path.Combine(directory, "received.json");
            var recordingPin = pin with { Arguments = "--record " + CommandLine.Quote(resultPath) };
            LaunchService.Launch(new DockEntry(recordingPin, null), values);
            var wait = Stopwatch.StartNew();
            while (!File.Exists(resultPath) && wait.ElapsedMilliseconds < 10000) Thread.Sleep(50);
            Check(File.Exists(resultPath) && values.SequenceEqual(JsonSerializer.Deserialize<string[]>(File.ReadAllText(resultPath))!), "real process receives original arguments and dropped filenames intact");
            File.Delete(resultPath); Directory.Delete(directory);

            using var helper = Process.Start(new ProcessStartInfo(exe) { ArgumentList = { "--windows", Environment.ProcessId.ToString() }, UseShellExecute = false })!;
            try
            {
                using var service = new WindowsService(System.Windows.Threading.Dispatcher.CurrentDispatcher);
                var enumerated = new List<WindowEntry>();
                var ready = Stopwatch.StartNew();
                while (enumerated.Count < 2 && ready.ElapsedMilliseconds < 10000)
                {
                    enumerated = service.Enumerate().Where(w => w.Title.StartsWith("APEX test window ", StringComparison.Ordinal)).ToList();
                    if (enumerated.Count < 2) Thread.Sleep(100);
                }
                Check(enumerated.Count == 2 && enumerated.All(w => DockModel.SameExecutable(w.Executable, exe)), "two actual windows from one process enumerate separately with exact EXE");
                Native.ShowWindowAsync(enumerated[0].Handle, 6);
                Thread.Sleep(200);
                Check(service.Enumerate().Any(w => w.Handle == enumerated[0].Handle) && Native.IsIconic(enumerated[0].Handle), "minimized windows remain in dock inventory");
                WindowsService.Activate(enumerated[0].Handle);
                Thread.Sleep(200);
                Check(!Native.IsIconic(enumerated[0].Handle), "activation restores a minimized window");
                service.Toggle(enumerated[0].Handle, enumerated[0].Handle);
                Thread.Sleep(200);
                Check(Native.IsIconic(enumerated[0].Handle), "active-at-press snapshot minimizes despite later focus changes");
                service.Toggle(enumerated[0].Handle, enumerated[1].Handle);
                Thread.Sleep(200);
                Check(!Native.IsIconic(enumerated[0].Handle), "inactive-at-press snapshot restores instead of minimizing");
                if (args.Contains("--ui") || args.Contains("--features-ui")) CheckDockClicks(enumerated[0].Handle, enumerated[1].Handle, args.Contains("--features-ui"));
                var actionTarget = WindowActions.Capture(enumerated[0].Handle);
                WindowActions.Send(actionTarget, WindowActions.Maximize); Thread.Sleep(200);
                Check(Native.IsZoomed(actionTarget.Window), "window menu command maximizes the selected window");
                WindowActions.Send(actionTarget, WindowActions.Restore); Thread.Sleep(200);
                Check(!Native.IsZoomed(actionTarget.Window), "window menu command restores the selected window");
                WindowActions.Send(actionTarget, WindowActions.Close); Thread.Sleep(200);
                Check(!Native.IsWindow(actionTarget.Window) && Native.IsWindow(enumerated[1].Handle), "normal close affects one window and keeps the other alive");
                var processTarget = WindowActions.Capture(enumerated[1].Handle);
                Check(processTarget.ProcessId == helper.Id, "termination target is the disposable helper process");
                WindowActions.Terminate(processTarget);
                Check(helper.WaitForExit(3000), "force termination ends the selected helper process");
            }
            finally { if (!helper.HasExited) { helper.Kill(); helper.WaitForExit(); } }
            Console.WriteLine($"All {passed} checks passed."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start(); Dispatcher.PushFrame(frame);
    }

    private static void CheckDockClicks(nint target, nint other, bool featuresOnly = false)
    {
        var previousSettings = Settings.Load();
        var application = new Application();
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/ApexDock;component/GlassTheme.xaml") });
        application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        Native.GetCursorPos(out var cursor);
        MainWindow? dock = null;
        try
        {
            shell.MinimizeAll(); Pump(300);
            // Keep the ordinary test windows clear of the dock while switching foreground.
            Native.SetWindowPos(target, 0, 900, 180, 250, 150, 0x14);
            Native.SetWindowPos(other, 0, 1180, 180, 250, 150, 0x14);
            dock = new MainWindow(Array.Empty<string>()); dock.Show(); Pump(500);
            if (featuresOnly) { CheckAppearanceAndReminders(dock); CheckAgeAndClose(dock); return; }
            if (!previousSettings.ShowWindowTitles) WithSettings(dock, dialog => Switch(dialog, "ShowWindowTitles").IsChecked = true);
            var entries = (StackPanel)dock.FindName("Entries");
            Button TargetButton() => entries.Children.OfType<Button>().Single(b => ((DockEntry)b.Tag).Window?.Handle == target);
            void ClickTarget()
            {
                TargetButton().BringIntoView(); dock.UpdateLayout(); Pump(50);
                var point = TargetButton().PointToScreen(new Point(23, 30));
                SetCursorPos((int)point.X, (int)point.Y);
                Pump(50);
                var hit = Native.WindowFromPoint(new Native.Point { X = (int)point.X, Y = (int)point.Y });
                if (hit != new System.Windows.Interop.WindowInteropHelper(dock).Handle)
                {
                    var hitClass = new System.Text.StringBuilder(128); Native.GetClassName(hit, hitClass, hitClass.Capacity);
                    Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(dock).Handle, out var dockBounds);
                    Native.GetWindowThreadProcessId(hit, out var hitPid); Native.GetWindowRect(hit, out var hitBounds);
                    throw new Exception($"Test click obscured: {hitClass}, pid={hitPid}, self={Environment.ProcessId}, hit={hit:X}, expected={new System.Windows.Interop.WindowInteropHelper(dock).Handle:X}, hitbounds={hitBounds.Left},{hitBounds.Top},{hitBounds.Right},{hitBounds.Bottom}, point={point}, dock bounds={dockBounds.Left},{dockBounds.Top},{dockBounds.Right},{dockBounds.Bottom}, visible={dock.IsVisible}");
                }
                if (SendInput(2, new[] { new Input { MouseFlags = 2 }, new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>()) != 2)
                    throw new Exception("Could not inject test click: " + Marshal.GetLastWin32Error());
                // Keep separate single-click cases outside the system double-click interval.
                Pump(Math.Max(600, System.Windows.Forms.SystemInformation.DoubleClickTime + 100));
            }
            WindowsService.Activate(target); Pump(250);
            Check(Native.GetForegroundWindow() == target, "UI regression starts with target genuinely foreground");
            ClickTarget();
            Check(Native.IsIconic(target), "physical click on active window's dock row minimizes it");
            Check(System.Windows.Automation.AutomationProperties.GetHelpText(TargetButton()) == L.T("Свёрнуто"), "dock indicator reports a minimized window immediately");
            var minimizedIcon = ((Grid)TargetButton().Content).Children.OfType<Grid>().First();
            Check(!minimizedIcon.Children.OfType<Border>().Any(b => b.Visibility == Visibility.Visible), "minimized windows have no left-side indicator");
            var caption = ((Grid)TargetButton().Content).Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().Last().Text;
            Check(caption.StartsWith(Path.GetFileNameWithoutExtension(Environment.ProcessPath)!, StringComparison.Ordinal) && !caption.Contains("Свёрнуто"), "visible window caption contains no textual state");
            ClickTarget();
            Check(!Native.IsIconic(target) && Native.GetForegroundWindow() == target, "second physical click restores and focuses the same window");
            Check(System.Windows.Automation.AutomationProperties.GetHelpText(TargetButton()) == L.T("Активно"), "dock indicator changes to active after restore");
            ClickTarget();
            Check(Native.IsIconic(target), "third physical click minimizes again");
            WindowsService.Activate(other); Pump(200);
            ClickTarget();
            Check(!Native.IsIconic(target) && Native.GetForegroundWindow() == target, "click switches from another application to target");
            Check(dock.Width == 300 && TargetButton().Content is Grid row && row.Children.OfType<StackPanel>().Any(), "titles are visible by default");
            Check(dock.FindName("TitlesButton") is null && dock.FindName("AddButton") is null, "footer action buttons are removed");
            WithSettings(dock, dialog =>
            {
                Check(dialog.Owner == dock && !Native.IsWindowEnabled(new System.Windows.Interop.WindowInteropHelper(dock).Handle), "settings dialog is modal and disables its dock owner");
                Switch(dialog, "ShowWindowTitles").IsChecked = false; Pump(100);
                Check(dock.Width < 300, "settings switch previews compact mode");
                Switch(dialog, "ShowWindowTitles").IsChecked = true; Pump(100);
                Check(dock.Width == 300, "settings switch restores named mode");
            });
            CheckWindowReorder(dock, target, other);
            CheckSingleInsertion(dock, target, other);
            var button = TargetButton();
            var point = button.PointToScreen(new Point(23, 30));
            SetCursorPos((int)point.X, (int)point.Y);
            SendInput(2, new[] { new Input { MouseFlags = 8 }, new Input { MouseFlags = 16 } }, Marshal.SizeOf<Input>());
            Pump(200);
            var context = button.ContextMenu!;
            Check(context.IsOpen && context.Items.OfType<MenuItem>().Any(i => (string?)i.Header == L.T("Закрыть окно"))
                && context.Items.OfType<MenuItem>().Any(i => (string?)i.Header == L.T("Завершить процесс…")), "physical right click opens window actions including close and kill");
            Check(context.Items.OfType<MenuItem>().All(i => i.Icon is not null), "modern context menu supplies vector icons for every command");
            string menuDirectory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "menu-preview"));
            Directory.CreateDirectory(menuDirectory);
            var menuImage = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(context.ActualWidth), (int)Math.Ceiling(context.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            menuImage.Render(context);
            var menuEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); menuEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(menuImage));
            using (var stream = File.Create(Path.Combine(menuDirectory, "context-menu.png"))) menuEncoder.Save(stream);
            context.IsOpen = false;
            var clockPanel = (Button)dock.FindName("ClockPanel");
            WithSettings(dock, dialog =>
            {
                Switch(dialog, "ShowClock").IsChecked = true; Pump(100);
                Check(clockPanel.Visibility == Visibility.Visible && ((TextBlock)dock.FindName("ClockTime")).Text.Contains(':'), "clock is enabled from settings");
                Switch(dialog, "ShowClock").IsChecked = false; Pump(100);
                Check(clockPanel.Visibility == Visibility.Collapsed, "clock is disabled from settings");
                Switch(dialog, "GlassEnabled").IsChecked = false; Pump(100);
                Check(dock.Background != System.Windows.Media.Brushes.Transparent, "glass can be disabled from settings");
                Switch(dialog, "GlassEnabled").IsChecked = true;
            });
            var pinCommand = button.ContextMenu.Items.OfType<MenuItem>().Single(i => System.Windows.Automation.AutomationProperties.GetAutomationId(i) == "PinWindow");
            pinCommand.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump(200);
            Check(entries.Children.OfType<Button>().Any(b => ((DockEntry)b.Tag).Pin?.Executable == Environment.ProcessPath), "running application can be pinned from its window menu");
            var pinned = entries.Children.OfType<Button>().First(b => ((DockEntry)b.Tag).Pin?.Executable == Environment.ProcessPath);
            var pinPoint = pinned.PointToScreen(new Point(23, 30));
            SetCursorPos((int)pinPoint.X, (int)pinPoint.Y);
            SendInput(2, new[] { new Input { MouseFlags = 8 }, new Input { MouseFlags = 16 } }, Marshal.SizeOf<Input>()); Pump(150);
            pinned.ContextMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == L.T("Открепить ярлык")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Pump(100);
            CheckFreeDrop(dock);
            CheckPinReorder(dock);
            CheckSizing(dock);
            CheckGlass(dock);
            CheckAppearanceAndReminders(dock);
            CheckAgeAndClose(dock);
            Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(dock).Handle, out var dockArea);
            WithSettings(dock, dialog => Switch(dialog, "AlwaysOnTop").IsChecked = false);
            Native.SetWindowPos(target, 0, dockArea.Left, dockArea.Top, dockArea.Right - dockArea.Left, 200, 0);
            WindowsService.Activate(target); Pump(200);
            var coverHit = Native.WindowFromPoint(new Native.Point { X = dockArea.Left + 70, Y = dockArea.Top + 70 });
            Check(coverHit == target || Native.IsChild(target, coverHit), "ordinary application windows cover the glass dock");
            WithSettings(dock, dialog => Switch(dialog, "AlwaysOnTop").IsChecked = true);
            Pump(150);
            var topHit = Native.WindowFromPoint(new Native.Point { X = dockArea.Left + 70, Y = dockArea.Top + 70 });
            Check(topHit == new System.Windows.Interop.WindowInteropHelper(dock).Handle && (Native.GetWindowLong(topHit, -20).ToInt64() & 8) != 0, "always-on-top mode keeps the dock above ordinary windows");
        }
        finally
        {
            dock?.Close();
            previousSettings.Save();
            shell.UndoMinimizeALL();
            Marshal.FinalReleaseComObject(shell);
            SetCursorPos(cursor.X, cursor.Y);
        }
    }

    private static void CheckGlass(MainWindow dock)
    {
        WithSettings(dock, dialog => CheckGlassInDialog(dock, dialog));
    }

    private static void CheckGlassInDialog(MainWindow dock, SettingsWindow dialog)
    {
        nint dockHandle = new System.Windows.Interop.WindowInteropHelper(dock).Handle;
        var sliders = SettingsControls(dialog).OfType<Slider>().ToDictionary(s => System.Windows.Automation.AutomationProperties.GetAutomationId(s));
        double originalTransparency = sliders["GlassTransparency"].Value, originalBlur = sliders["BlurAmount"].Value, originalFont = sliders["ClockFontSize"].Value;
        SelectSettingsControl(dialog, sliders["GlassTransparency"]);
        CheckSliderDrag(sliders["GlassTransparency"]);
        sliders["GlassTransparency"].Value = originalTransparency;
        Native.GetWindowRect(dockHandle, out var bounds);
        nint desktopView = 0;
        Native.EnumWindows((candidate, _) =>
        {
            desktopView = Native.FindWindowEx(candidate, 0, "SHELLDLL_DefView", null);
            return desktopView == 0;
        }, 0);
        var patch = new Window { Width = dock.Width, Height = dock.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true };
        try
        {
            patch.Show();
            nint patchHandle = new System.Windows.Interop.WindowInteropHelper(patch).Handle;
            System.Windows.Interop.HwndSource.FromHwnd(patchHandle).CompositionTarget.RenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            // Keep the backing directly below our compositor, even if a game remains above the desktop.
            nint backdrop = dockHandle;
            Native.EnumWindows((candidate, _) =>
            {
                Native.GetWindowThreadProcessId(candidate, out uint pid); if (pid != Environment.ProcessId) return true;
                var cls = new System.Text.StringBuilder(128); Native.GetClassName(candidate, cls, cls.Capacity); Native.GetWindowRect(candidate, out var box);
                if (cls.ToString() != "ApexDockGlassBackdrop" || box.Left != bounds.Left || box.Top != bounds.Top || box.Right != bounds.Right || box.Bottom != bounds.Bottom) return true;
                backdrop = candidate; return false;
            }, 0);
            Native.SetWindowPos(patchHandle, backdrop, bounds.Left, bounds.Top, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top, 0x50);
            // The background pixel checks must not include the modal settings dialog.
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(dialog).Handle, 0, bounds.Right + 80, 50, 0, 0, 0x11);
            var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "glass-proof"));
            Directory.CreateDirectory(directory);
            System.Drawing.Bitmap Capture(string name)
            {
                var bitmap = new System.Drawing.Bitmap(bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
                using var graphics = System.Drawing.Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size);
                bitmap.Save(Path.Combine(directory, name + ".png"));
                return bitmap;
            }
            patch.Background = System.Windows.Media.Brushes.Crimson; Pump(400);
            SetCursorPos(bounds.Right + 20, bounds.Top - 20); Pump(100);
            using var red = Capture("red-under-glass");
            patch.Background = System.Windows.Media.Brushes.DodgerBlue; Pump(400);
            using var blue = Capture("blue-under-glass");
            bool outsideCorners = new[] { (2, 2), (red.Width - 3, 2), (2, red.Height - 3), (red.Width - 3, red.Height - 3) }
                .All(point => { var pixel = red.GetPixel(point.Item1, point.Item2); return Math.Abs(pixel.R - 220) < 6 && Math.Abs(pixel.G - 20) < 6 && Math.Abs(pixel.B - 60) < 6; });
            Check(outsideCorners, "all four rounded corners reveal the desktop with no opaque frame");
            int changes = 0;
            for (int x = 20; x < red.Width - 20; x += 8)
                for (int y = 25; y < Math.Min(red.Height - 20, 60); y += 5)
                {
                    var a = red.GetPixel(x, y); var b = blue.GetPixel(x, y);
                    if (Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 15) changes++;
                }
            Check(changes > 10, "live background color changes are visible through dock glass");
            var pattern = new System.Windows.Media.DrawingGroup();
            pattern.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.Crimson, null, new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 4, 8))));
            pattern.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.DodgerBlue, null, new System.Windows.Media.RectangleGeometry(new Rect(4, 0, 4, 8))));
            patch.Background = new System.Windows.Media.DrawingBrush(pattern) { TileMode = System.Windows.Media.TileMode.Tile, ViewportUnits = System.Windows.Media.BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 8, 8) };
            Pump(500);
            using var stripes = Capture("blurred-stripes");
            double solidDifference = 0, sharpestEdge = 0;
            for (int x = 65; x < 120; x++)
            {
                var r = red.GetPixel(x, 30); var b = blue.GetPixel(x, 30);
                solidDifference += Math.Abs((r.R - r.B) - (b.R - b.B));
                var a = stripes.GetPixel(x, 30); var next = stripes.GetPixel(x + 1, 30);
                sharpestEdge = Math.Max(sharpestEdge, Math.Abs((a.R - a.B) - (next.R - next.B)));
            }
            solidDifference /= 55;
            Check(solidDifference > 10 && sharpestEdge < solidDifference * .6, "native blur softens high-frequency background edges");
            pattern.Children.Clear();
            pattern.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.Crimson, null, new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 40, 80))));
            pattern.Children.Add(new System.Windows.Media.GeometryDrawing(System.Windows.Media.Brushes.DodgerBlue, null, new System.Windows.Media.RectangleGeometry(new Rect(40, 0, 40, 80))));
            ((System.Windows.Media.DrawingBrush)patch.Background).Viewport = new Rect(0, 0, 80, 80);
            sliders["BlurAmount"].Value = 0; Pump(400);
            using var clear = Capture("blur-zero");
            sliders["BlurAmount"].Value = 48; Pump(400);
            using var strong = Capture("blur-strong");
            double Edge(System.Drawing.Bitmap image)
            {
                double edge = 0;
                for (int x = 60; x < 125; x++) { var a = image.GetPixel(x, 30); var b = image.GetPixel(x + 1, 30); edge = Math.Max(edge, Math.Abs((a.R - a.B) - (b.R - b.B))); }
                return edge;
            }
            Check(Edge(clear) > Edge(strong) * 1.5 + 3, "blur slider changes real background softness immediately");
            patch.Background = System.Windows.Media.Brushes.Crimson;
            sliders["GlassTransparency"].Value = 0; Pump(300);
            using var opaque = Capture("transparency-zero");
            sliders["GlassTransparency"].Value = 95; Pump(300);
            using var transparent = Capture("transparency-high");
            Check(Math.Abs(opaque.GetPixel(80, 30).R - transparent.GetPixel(80, 30).R) > 40, "transparency slider changes tint opacity immediately");
            var clockCheckbox = Switch(dialog, "ShowClock");
            clockCheckbox.IsChecked = true;
            sliders["ClockFontSize"].Value = 48; Pump(100);
            Check(((TextBlock)dock.FindName("ClockTime")).FontSize == 48, "clock font slider updates the live clock");
            var settingsShot = new System.Windows.Media.Imaging.RenderTargetBitmap((int)dialog.ActualWidth, (int)dialog.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            settingsShot.Render(dialog);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(settingsShot));
            using (var stream = File.Create(Path.Combine(directory, "appearance-settings.png"))) encoder.Save(stream);
            sliders["GlassTransparency"].Value = originalTransparency; sliders["BlurAmount"].Value = originalBlur; sliders["ClockFontSize"].Value = originalFont; clockCheckbox.IsChecked = false;
            dialog.Close();
        }
        finally { patch.Close(); if (dialog.IsVisible) dialog.Close(); }
    }

    private static void CheckFreeDrop(MainWindow dock, string[]? paths = null)
    {
        paths ??= new[] { Environment.ProcessPath! };
        var source = new Border { Background = System.Windows.Media.Brushes.SteelBlue, Child = new TextBlock { Text = "APEX Dock drag test", Foreground = System.Windows.Media.Brushes.White, Margin = new Thickness(12) } };
        var sourceWindow = new Window { Content = source, Title = "APEX Dock drag source", Width = 230, Height = 100, Left = 500, Top = 150, ShowInTaskbar = false };
        Thread? input = null;
        try
        {
            sourceWindow.Show(); Pump(150);
            var start = source.PointToScreen(new Point(30, 20));
            var zone = (Border)dock.FindName("DropZone");
            var finish = zone.PointToScreen(new Point(zone.ActualWidth / 2, zone.ActualHeight / 2));
            SetCursorPos((int)start.X, (int)start.Y);
            SendInput(1, new[] { new Input { MouseFlags = 2 } }, Marshal.SizeOf<Input>()); Pump(50);
            input = new Thread(() =>
            {
                Native.SetThreadDpiAwarenessContext(-4);
                Thread.Sleep(150);
                for (int step = 1; step <= 8; step++)
                {
                    SetCursorPos((int)(start.X + (finish.X - start.X) * step / 8), (int)(start.Y + (finish.Y - start.Y) * step / 8));
                    Thread.Sleep(45);
                }
                Thread.Sleep(150);
                SendInput(1, new[] { new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>());
            }) { IsBackground = true };
            input.Start();
            var data = new DataObject(DataFormats.FileDrop, paths);
            var effect = DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
            input.Join(2000); Pump(150);
            var entries = (StackPanel)dock.FindName("Entries");
            Check(effect == DragDropEffects.Copy && paths.All(path => entries.Children.OfType<Button>().Any(b => ((DockEntry)b.Tag).Pin?.LaunchPath == path)), "real OLE file drop on the free zone pins a shortcut or executable");
        }
        finally
        {
            input?.Join(2000);
            SendInput(1, new[] { new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>());
            sourceWindow.Close();
        }
    }

    private static ListBox SettingsNav(SettingsWindow dialog) => ((Grid)((Grid)dialog.Content).Children[1]).Children.OfType<ListBox>().Single();
    private static IEnumerable<UIElement> PanelControls(Panel panel)
    {
        foreach (UIElement child in panel.Children) { yield return child; if (child is Panel nested) foreach (var item in PanelControls(nested)) yield return item; }
    }
    private static IEnumerable<UIElement> SettingsControls(SettingsWindow dialog) => SettingsNav(dialog).Items.Cast<ListBoxItem>().SelectMany(item => PanelControls((StackPanel)item.Tag));
    private static void SelectSettingsControl(SettingsWindow dialog, FrameworkElement control)
    {
        var nav = SettingsNav(dialog);
        nav.SelectedItem = nav.Items.Cast<ListBoxItem>().Single(item => PanelControls((StackPanel)item.Tag).Contains(control));
        control.BringIntoView(); Pump(50);
    }
    private static CheckBox Switch(SettingsWindow dialog, string id)
    {
        var control = SettingsControls(dialog).OfType<CheckBox>().Single(control => System.Windows.Automation.AutomationProperties.GetAutomationId(control) == id);
        SelectSettingsControl(dialog, control); return control;
    }

    private static void WithSettings(MainWindow dock, Action<SettingsWindow> action)
    {
        Exception? failure = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var dialog = Application.Current.Windows.OfType<SettingsWindow>().Single();
            try { action(dialog); } catch (Exception e) { failure = e; }
            finally { dialog.Close(); }
        };
        timer.Start();
        dock.ContextMenu.Items.OfType<MenuItem>().Single(i => System.Windows.Automation.AutomationProperties.GetAutomationId(i) == "OpenAppearance").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        timer.Stop();
        if (failure is not null) throw failure;
    }

    private static void DragRow(FrameworkElement source, FrameworkElement target)
    {
        source.BringIntoView(); Pump(100);
        var start = source.PointToScreen(new Point(26, 32));
        var finish = target.PointToScreen(new Point(26, 7));
        var sourceWindow = Window.GetWindow(source);
        var sourceHandle = new System.Windows.Interop.WindowInteropHelper(sourceWindow).Handle;
        if (sourceWindow is MainWindow main)
        {
            Native.GetWindowRect(sourceHandle, out var placement);
            typeof(MainWindow).GetMethod("Position", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(main, new object[] { placement.Left, placement.Top });
        }
        else Native.SetWindowPos(sourceHandle, -1, 0, 0, 0, 0, 0x13);
        Native.GetCursorPos(out var oldCursor);
        SetCursorPos((int)start.X, (int)start.Y);
        Pump(80);
        var hit = Native.WindowFromPoint(new Native.Point { X = (int)start.X, Y = (int)start.Y });
        if (hit != sourceHandle) throw new Exception($"Drag source is obscured at {start}; target={finish}, hit={hit:X}, expected={sourceHandle:X}");
        using var dragStarted = new ManualResetEventSlim();
        bool targetPositioned = false;
        System.Windows.GiveFeedbackEventHandler feedback = (_, _) =>
        {
            if (targetPositioned) return;
            targetPositioned = true;
            // Bringing a distant target into view before mouse-down can hide the source.
            // Scroll only after OLE owns the gesture, then use the target's current position.
            target.BringIntoView(); sourceWindow.UpdateLayout();
            if (sourceWindow is MainWindow dock)
            {
                // Keep the destination away from edge autoscroll while testing its drop position.
                var viewport = (ScrollViewer)dock.FindName("Scroller"); var entries = (StackPanel)dock.FindName("Entries");
                viewport.ScrollToVerticalOffset(target.TranslatePoint(new Point(), entries).Y - viewport.ViewportHeight / 2);
                sourceWindow.UpdateLayout();
            }
            finish = target.PointToScreen(new Point(26, 7));
            dragStarted.Set();
        };
        source.AddHandler(DragDrop.GiveFeedbackEvent, feedback, true);
        SendInput(1, new[] { new Input { MouseFlags = 2 } }, Marshal.SizeOf<Input>()); Pump(50);
        bool began = false;
        var screen = System.Windows.Forms.SystemInformation.VirtualScreen;
        void Move(double x, double y) => SendInput(1, new[] { new Input { X = (int)Math.Round((x - screen.Left) * 65535 / (screen.Width - 1)), Y = (int)Math.Round((y - screen.Top) * 65535 / (screen.Height - 1)), MouseFlags = 0xC001 } }, Marshal.SizeOf<Input>());
        var input = new Thread(() =>
        {
            Native.SetThreadDpiAwarenessContext(-4);
            Move(start.X + 16, start.Y + 12);
            began = dragStarted.Wait(2500);
            if (!began) { SendInput(1, new[] { new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>()); return; }
            for (int i = 1; i <= 10; i++) { Move(start.X + (finish.X - start.X) * i / 10, start.Y + (finish.Y - start.Y) * i / 10); Thread.Sleep(80); }
            Thread.Sleep(350); SendInput(1, new[] { new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>());
        }) { IsBackground = true };
        input.Start(); Pump(4200); input.Join(2000); Pump(250);
        source.RemoveHandler(DragDrop.GiveFeedbackEvent, feedback);
        if (!began) throw new Exception("The physical drag did not enter OLE drag-and-drop before the input timeout.");
    }

    private static void CheckWindowReorder(MainWindow dock, nint a, nint b)
    {
        var entries = (StackPanel)dock.FindName("Entries");
        var rows = entries.Children.OfType<Button>().Where(button => ((DockEntry)button.Tag).Window?.Handle is var handle && (handle == a || handle == b)).ToList();
        var firstKey = ((DockEntry)rows[0].Tag).Key; var movedKey = ((DockEntry)rows[1].Tag).Key;
        DragRow(rows[1], rows[0]);
        var keys = entries.Children.OfType<Button>().Select(button => ((DockEntry)button.Tag).Key).ToList();
        Check(keys.IndexOf(movedKey) < keys.IndexOf(firstKey), "physical row drag changes unpinned window order");
        WindowsService.Activate(a); Pump(300);
        keys = entries.Children.OfType<Button>().Select(button => ((DockEntry)button.Tag).Key).ToList();
        Check(keys.IndexOf(movedKey) < keys.IndexOf(firstKey), "window order survives foreground and enumeration changes");
    }

    private static void CheckPinReorder(MainWindow dock)
    {
        string directory = Path.Combine(Path.GetTempPath(), "ApexDockOrder-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string linkPath = Path.Combine(directory, "Test pinned shortcut.lnk");
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(linkPath);
            ((dynamic)shortcut).TargetPath = Environment.ProcessPath;
            ((dynamic)shortcut).Arguments = "--record " + CommandLine.Quote(Path.Combine(directory, "unexpected-launch.json")) + " clicked";
            ((dynamic)shortcut).Save();
            CheckFreeDrop(dock, new[] { linkPath });
            var entries = (StackPanel)dock.FindName("Entries");
            var source = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Pin?.LaunchPath == linkPath);
            var target = entries.Children.OfType<Button>().First(button => ((DockEntry)button.Tag).Pin?.LaunchPath == Environment.ProcessPath);
            var sourceEntry = (DockEntry)source.Tag; var targetEntry = (DockEntry)target.Tag;
            DragRow(source, target);
            var pins = entries.Children.OfType<Button>().Select(button => ((DockEntry)button.Tag).Pin).Where(pin => pin is not null).ToList();
            Check(pins.IndexOf(sourceEntry.Pin) < pins.IndexOf(targetEntry.Pin), "physical row drag reorders pinned shortcuts");
            var reloaded = Settings.Load();
            Check(reloaded.Pins.FindIndex(pin => pin.Id == sourceEntry.Pin!.Id) < reloaded.Pins.FindIndex(pin => pin.Id == targetEntry.Pin!.Id), "pinned order is saved and survives settings reload");
            Check(!File.Exists(Path.Combine(directory, "unexpected-launch.json")), "reordering a shortcut does not launch its application");
            var fresh = new MainWindow(Array.Empty<string>());
            try
            {
                fresh.Show(); Pump(200);
                var restored = ((StackPanel)fresh.FindName("Entries")).Children.OfType<Button>().Select(button => ((DockEntry)button.Tag).Pin?.Id).ToList();
                Check(restored.IndexOf(sourceEntry.Pin!.Id) < restored.IndexOf(targetEntry.Pin!.Id), "a fresh dock instance restores the saved pinned order");
            }
            finally { fresh.Close(); }
            source = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Pin?.Id == sourceEntry.Pin!.Id);
            DragRow(source, (Border)dock.FindName("WindowDropZone"));
            Check(!Settings.Load().Pins.Any(pin => pin.Id == sourceEntry.Pin!.Id), "dragging a pinned window into normal windows removes its pin persistently");
            nint movedWindow = sourceEntry.Window!.Handle;
            var ordinary = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Window?.Handle == movedWindow);
            Check(((DockEntry)ordinary.Tag).Pin is null, "the dragged window remains visible in the normal group");
            int countBefore = Settings.Load().Pins.Count;
            DragRow(ordinary, (Border)dock.FindName("DropZone"));
            Check(Settings.Load().Pins.Count == countBefore && entries.Children.OfType<Button>().Any(button => ((DockEntry)button.Tag).Pin is not null && ((DockEntry)button.Tag).Window?.Handle == movedWindow), "dragging a sibling window to pins reuses its application pin and assigns the dragged window");
            var remaining = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Pin?.Id == targetEntry.Pin!.Id);
            DragRow(remaining, (Border)dock.FindName("WindowDropZone"));
            ordinary = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Window?.Handle == movedWindow);
            DragRow(ordinary, (Border)dock.FindName("DropZone"));
            Check(Settings.Load().Pins.Any(pin => DockModel.SameExecutable(pin.Executable, Environment.ProcessPath)) && entries.Children.OfType<Button>().Any(button => ((DockEntry)button.Tag).Pin is not null && ((DockEntry)button.Tag).Window?.Handle == movedWindow), "dragging an unpinned application to the pin zone creates and saves its launcher");
        }
        finally
        {
            if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
            foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
            Directory.Delete(directory);
        }
    }

    private static void CheckSliderDrag(Slider slider)
    {
        slider.BringIntoView(); Pump(100);
        slider.ApplyTemplate();
        var track = (System.Windows.Controls.Primitives.Track)slider.Template.FindName("PART_Track", slider);
        var thumb = track.Thumb;
        Check(thumb.Template.FindName("ThumbCore", thumb) is System.Windows.Shapes.Ellipse, "WinUI-style slider uses a round accent thumb");
        double before = slider.Value;
        var start = thumb.PointToScreen(new Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
        var finish = slider.PointToScreen(new Point(slider.ActualWidth * (before < 50 ? .8 : .25), slider.ActualHeight / 2));
        SetCursorPos((int)start.X, (int)start.Y);
        SendInput(1, new[] { new Input { MouseFlags = 2 } }, Marshal.SizeOf<Input>()); Pump(50);
        var input = new Thread(() =>
        {
            Native.SetThreadDpiAwarenessContext(-4);
            for (int i = 1; i <= 8; i++) { SetCursorPos((int)(start.X + (finish.X - start.X) * i / 8), (int)(start.Y + (finish.Y - start.Y) * i / 8)); Thread.Sleep(45); }
            SendInput(1, new[] { new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>());
        }) { IsBackground = true };
        input.Start(); Pump(700); input.Join(1000);
        Check(Math.Abs(slider.Value - before) > 10, "physical dragging of the restyled slider updates its value");
    }

    private static void CheckSizing(MainWindow dock)
    {
        var original = Settings.Load();
        WithSettings(dock, dialog =>
        {
            var sliders = SettingsControls(dialog).OfType<Slider>().ToDictionary(s => System.Windows.Automation.AutomationProperties.GetAutomationId(s));
            sliders["IconSize"].Value = 64; sliders["PanelWidth"].Value = 480;
            Switch(dialog, "ShowClock").IsChecked = true;
            sliders["ClockFontSize"].Value = 160; sliders["DateFontSize"].Value = 32; Pump(450);
            var button = ((StackPanel)dock.FindName("Entries")).Children.OfType<Button>().First();
            var iconBox = ((Grid)button.Content).Children.OfType<Grid>().First();
            Check(iconBox.Children.OfType<Image>().First().Width == 64 && dock.Width == 480, "icon size and panel width sliders preview live");
            Check(((TextBlock)dock.FindName("ClockTime")).FontSize == 160 && ((TextBlock)dock.FindName("ClockDate")).FontSize == 32, "larger clock and independent date fonts preview live");
            var saved = Settings.Load();
            Check(saved.IconSize == 64 && saved.PanelWidth == 480 && saved.ClockFontSize == 160 && saved.DateFontSize == 32, "all size preferences are saved automatically");
            Switch(dialog, "ShowWindowTitles").IsChecked = false; sliders["PanelWidth"].Value = 160;
            Check(dock.Width == 160, "compact mode has an adjustable width");
            Switch(dialog, "ShowWindowTitles").IsChecked = true;
            Check(dock.Width == 480 && sliders["PanelWidth"].Value == 480, "named mode restores its separate width");
        });
        var fresh = new MainWindow(Array.Empty<string>());
        try
        {
            fresh.Show(); Pump(200);
            var button = ((StackPanel)fresh.FindName("Entries")).Children.OfType<Button>().First();
            var icon = ((Grid)button.Content).Children.OfType<Grid>().First().Children.OfType<Image>().First();
            Check(fresh.Width == 480 && icon.Width == 64 && ((TextBlock)fresh.FindName("ClockTime")).FontSize == 160 && ((TextBlock)fresh.FindName("ClockDate")).FontSize == 32, "a fresh dock restores icon, width, clock and date sizes");
        }
        finally { fresh.Close(); }
        WithSettings(dock, dialog =>
        {
            var sliders = SettingsControls(dialog).OfType<Slider>().ToDictionary(s => System.Windows.Automation.AutomationProperties.GetAutomationId(s));
            sliders["IconSize"].Value = original.IconSize; sliders["PanelWidth"].Value = original.PanelWidth;
            sliders["ClockFontSize"].Value = original.ClockFontSize; sliders["DateFontSize"].Value = original.DateFontSize;
            Switch(dialog, "ShowWindowTitles").IsChecked = false; sliders["PanelWidth"].Value = original.CompactPanelWidth;
            Switch(dialog, "ShowWindowTitles").IsChecked = true; Switch(dialog, "ShowClock").IsChecked = original.ShowClock;
        });
    }

    private static void CheckSingleInsertion(MainWindow dock, nint a, nint b)
    {
        var entries = (StackPanel)dock.FindName("Entries");
        var source = entries.Children.OfType<Button>().Single(button => ((DockEntry)button.Tag).Window?.Title == "APEX drag fixture");
        var target = entries.Children.OfType<Button>().First(button => ((DockEntry)button.Tag).Window?.Handle == a);
        bool ghost = false, gap = false, hiddenSource = false;
        System.Windows.GiveFeedbackEventHandler inspect = (_, _) =>
        {
            ghost |= Application.Current.Windows.OfType<DragPreviewWindow>().Any(w => w.IsVisible);
            gap |= entries.Children.OfType<Border>().Count(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) == "RowDropGap") == 1;
            hiddenSource |= source.Visibility == Visibility.Collapsed;
        };
        source.AddHandler(DragDrop.GiveFeedbackEvent, inspect, true);
        DragRow(source, target); source.RemoveHandler(DragDrop.GiveFeedbackEvent, inspect);
        Check(ghost && gap && hiddenSource, "dragging shows a floating row and one full-size insertion gap");
        Check(!Application.Current.Windows.OfType<DragPreviewWindow>().Any() && entries.Children.OfType<Border>().All(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) != "RowDropGap"), "drop removes the floating preview and temporary insertion gap");
    }
    private static void CheckStartupRegistration()
    {
        string isolated = @"Software\ApexDock.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            var startup = new StartupRegistration(isolated);
            Check(!startup.Enabled, "startup registration starts disabled in an empty key");
            startup.SetEnabled(true, @"C:\Program Files\APEX Dock\ApexDock.exe");
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(isolated))
                Check(startup.Enabled && (string?)key?.GetValue("ApexDock") == "\"C:\\Program Files\\APEX Dock\\ApexDock.exe\"", "startup registration quotes executable paths with spaces");
            startup.SetEnabled(false); Check(!startup.Enabled, "startup registration can be removed");
        }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(isolated, false); }
    }

    private static void CheckTaskbarImport()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ApexDockImport-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string source = Path.Combine(directory, "Pinned application.lnk"), destination = Path.Combine(directory, "Copied");
        object? shell = null, shortcut = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            shortcut = ((dynamic)shell!).CreateShortcut(source);
            ((dynamic)shortcut).TargetPath = Environment.ProcessPath;
            ((dynamic)shortcut).Arguments = "--record test.json example"; ((dynamic)shortcut).Save();
            var candidates = TaskbarImporter.Discover(directory);
            var settings = new Settings();
            var result = TaskbarImporter.Import(settings, candidates, destination);
            Check(candidates.Count == 1 && result.Added == 1 && settings.Pins.Single().Arguments == "--record test.json example", "taskbar shortcut import preserves launch arguments");
            Check(settings.Pins.Single().LaunchPath.StartsWith(destination, StringComparison.OrdinalIgnoreCase) && File.Exists(source), "import copies shortcuts without changing the taskbar source");
            result = TaskbarImporter.Import(settings, candidates, destination);
            Check(result.Added == 0 && result.Skipped == 1 && settings.Pins.Count == 1, "repeated taskbar import does not duplicate launchers");
            File.Delete(source); Check(File.Exists(settings.Pins.Single().LaunchPath), "imported shortcut survives removal of its taskbar source");
        }
        finally
        {
            if (shortcut is not null) Marshal.FinalReleaseComObject(shortcut);
            if (shell is not null) Marshal.FinalReleaseComObject(shell);
            foreach (string path in Directory.GetFiles(directory)) File.Delete(path);
            if (Directory.Exists(destination)) { foreach (string path in Directory.GetFiles(destination)) File.Delete(path); Directory.Delete(destination); }
            Directory.Delete(directory);
        }
    }

    private static void CheckAgeAndClose(MainWindow dock)
    {
        WithSettings(dock, dialog => { Switch(dialog, "ShowWindowAge").IsChecked = true; Switch(dialog, "ShowCloseButtons").IsChecked = true; });
        using var process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "--age-window" }, UseShellExecute = false })!;
        try
        {
            var entries = (StackPanel)dock.FindName("Entries");
            Button? Row() => entries.Children.OfType<Button>().FirstOrDefault(button => ((DockEntry)button.Tag).Window?.Title == "APEX age fixture");
            var wait = Stopwatch.StartNew();
            while (Row() is null && wait.ElapsedMilliseconds < 5000) Pump(100);
            var button = Row() ?? throw new Exception("Age fixture did not appear.");
            Check(((DockEntry)button.Tag).Window!.ExactWindowTime, "newly opened windows have a captured window-creation timestamp");
            string first = ((TextBlock)button.Resources["AgeLabel"]).Text;
            var ageWait = Stopwatch.StartNew();
            while (((TextBlock)Row()!.Resources["AgeLabel"]).Text == first && ageWait.ElapsedMilliseconds < 3500) Pump(100);
            Check(((TextBlock)Row()!.Resources["AgeLabel"]).Text != first, "window age updates live");
            WithSettings(dock, dialog => Switch(dialog, "ShowWindowAge").IsChecked = false);
            Check(Row()!.Resources["AgeLabel"] is null, "window age display can be disabled");
            WithSettings(dock, dialog => Switch(dialog, "ShowWindowAge").IsChecked = true);
            button = Row()!; button.BringIntoView(); Pump(100);
            var close = ((Grid)button.Content).Children.OfType<Button>().Single(control => System.Windows.Automation.AutomationProperties.GetAutomationId(control) == "CloseWindowButton");
            SetCursorPos(1700, 600); Pump(80);
            Check(close.Visibility == Visibility.Collapsed, "close button is hidden when the pointer leaves the row");
            var rowPoint = button.PointToScreen(new Point(30, 30)); SetCursorPos((int)rowPoint.X, (int)rowPoint.Y); Pump(120);
            button = Row()!;
            close = ((Grid)button.Content).Children.OfType<Button>().Single(control => System.Windows.Automation.AutomationProperties.GetAutomationId(control) == "CloseWindowButton");
            var hoverWait = Stopwatch.StartNew();
            while (!button.IsMouseOver && hoverWait.ElapsedMilliseconds < 1500)
            {
                button.BringIntoView(); Pump(60); rowPoint = button.PointToScreen(new Point(30, 30)); SetCursorPos((int)rowPoint.X, (int)rowPoint.Y); Pump(120);
            }
            if (close.Visibility != Visibility.Visible) Console.WriteLine($"Close hover: row={button.IsMouseOver}, loaded={close.IsLoaded}, enabled={dock.IsEnabled}, point={rowPoint}, hit={Native.WindowFromPoint(new Native.Point { X = (int)rowPoint.X, Y = (int)rowPoint.Y }):X}, dock={new System.Windows.Interop.WindowInteropHelper(dock).Handle:X}");
            Check(close.Visibility == Visibility.Visible, "close button appears when hovering its window row");
            var point = close.PointToScreen(new Point(12, 12));
            SetCursorPos((int)point.X, (int)point.Y); Pump(80);
            var closeSurface = (Border)close.Template.FindName("CloseSurface", close);
            Check(closeSurface.BorderThickness == new Thickness(0) && closeSurface.CornerRadius.TopLeft == 16 && ReferenceEquals(closeSurface.Background, Appearance.Brush("HoverBrush")), "close button restores the round accent hover without an outline");
            SendInput(2, new[] { new Input { MouseFlags = 2 }, new Input { MouseFlags = 4 } }, Marshal.SizeOf<Input>()); Pump(300);
            Check(process.WaitForExit(3000), "physical click on the row close button closes only its target window");
        }
        finally { if (!process.HasExited) { process.Kill(); process.WaitForExit(); } }
        using var killProcess = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { ArgumentList = { "--kill-fixture" }, UseShellExecute = false })!;
        try
        {
            var entries = (StackPanel)dock.FindName("Entries");
            Button? Row() => entries.Children.OfType<Button>().FirstOrDefault(button => ((DockEntry)button.Tag).Title == "APEX kill fixture A");
            var wait = Stopwatch.StartNew(); while (Row() is null && wait.ElapsedMilliseconds < 5000) Pump(100);
            var button = Row() ?? throw new Exception("Kill fixture did not appear.");
            var handles = entries.Children.OfType<Button>().Select(b => (DockEntry)b.Tag).Where(i => i.Title.StartsWith("APEX kill fixture ")).Select(i => i.Window!.Handle).ToArray();
            button.BringIntoView(); Pump(100); var at = button.PointToScreen(new Point(30, 30)); SetCursorPos((int)at.X, (int)at.Y); Pump(100);
            var close = ((Grid)button.Content).Children.OfType<Button>().Single(); var point = close.PointToScreen(new Point(12, 12)); SetCursorPos((int)point.X, (int)point.Y); Pump(80);
            SendInput(2, new[] { new Input { MouseFlags = 0x20 }, new Input { MouseFlags = 0x40 } }, Marshal.SizeOf<Input>()); Pump(250);
            Check(killProcess.WaitForExit(3000) && handles.All(h => !Native.IsWindow(h)), "middle click on close terminates the process and all of its windows");
        }
        finally { if (!killProcess.HasExited) { killProcess.Kill(); killProcess.WaitForExit(); } }
        WithSettings(dock, dialog => Switch(dialog, "ShowCloseButtons").IsChecked = false);
    }

    private static void CheckRemindersAndSorting()
    {
        var now = new DateTimeOffset(2026, 11, 29, 10, 15, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 11, 29)));
        Check(ReminderParser.TryParse("Установи таймер на 20 минут", now, out var ru) && ru!.Due == now.AddMinutes(20), "Russian timer phrase creates the requested duration");
        Check(ReminderParser.TryParse("Set a timer for 1 hour 20 minutes", now, out var en) && en!.Due == now.AddMinutes(80), "English timer phrase supports combined units");
        Check(ReminderParser.TryParse("Установи будильник на 8 часов", now, out var alarm) && alarm!.Due.LocalDateTime.Hour == 8 && alarm.Due > now, "Russian alarm phrase uses the next local occurrence");
        Check(ReminderParser.TryParse("Alarm at 8:30 pm", now, out alarm) && alarm!.Due.LocalDateTime.Hour == 20 && alarm.Due.LocalDateTime.Minute == 30, "English alarm phrase supports 12-hour time");
        Check(!ReminderParser.TryParse("timer for -5 minutes", now, out _) && !ReminderParser.TryParse("timer 0 seconds", now, out _) && !ReminderParser.TryParse("alarm at 25:00", now, out _) && !ReminderParser.TryParse("alarm at 8:65", now, out _), "invalid durations and clock times are rejected");
        var reminders = new[] { new Reminder { Due = now.AddMinutes(-2) }, new Reminder { Due = now.AddSeconds(-1) }, new Reminder { Due = now.AddMinutes(5) } };
        Check(ReminderParser.TakeDue(reminders, now).Count == 2 && ReminderParser.TakeDue(reminders, now).Count == 0 && !reminders[2].Fired, "overdue reminders fire together exactly once after a sleep or restart");
        var restored = JsonSerializer.Deserialize<Reminder[]>(JsonSerializer.Serialize(reminders))!;
        Check(restored[0].Fired && restored[2].Due == reminders[2].Due, "reminder timestamps and delivered state survive serialization");
        var rows = new[] { new DockEntry(null, new WindowEntry(1, "Zulu", "z.exe", now.AddMinutes(-2))), new DockEntry(null, new WindowEntry(2, "Alpha", "a.exe", now)) };
        Check(WindowSorting.Sort(rows, "title", new()).First() == rows[1] && WindowSorting.Sort(rows, "newest", new()).First() == rows[1] && WindowSorting.Sort(rows, "oldest", new()).First() == rows[0], "window sorting supports titles and both age directions");
        Check(WindowSorting.Sort(rows, "manual", new() { 2, 1 }).First() == rows[1], "manual order is preserved independently of automatic sorts");
    }

    private static void CheckAppearanceAndReminders(MainWindow dock)
    {
        var original = Settings.Load();
        WithSettings(dock, dialog =>
        {
            Check(SettingsNav(dialog).Items.Count == 8, "settings have eight navigable feature sections including Layout and About");
            var theme = SettingsControls(dialog).OfType<ComboBox>().Single(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) == "Theme");
            theme.SelectedIndex = 2; Pump(100); Check(Appearance.Dark, "dark theme previews immediately");
            theme.SelectedIndex = 1; Pump(100); Check(!Appearance.Dark && ((System.Windows.Media.SolidColorBrush)Appearance.Brush("TextBrush")).Color.R < 50, "light theme uses readable dark text");
            Switch(dialog, "UseSystemAccent").IsChecked = false;
            var previousAccent = Appearance.Accent;
            WithAccentDialog(dialog, colorDialog =>
            {
                Check(colorDialog.Owner == dialog && !Native.IsWindowEnabled(new System.Windows.Interop.WindowInteropHelper(dialog).Handle), "color selection opens a modal dialog owned by settings");
                FindUi<ModernWpf.Controls.ColorPicker>(colorDialog, "AccentColorPicker").Color = System.Windows.Media.Color.FromRgb(255, 85, 136);
                Check(Appearance.Accent == System.Windows.Media.Color.FromRgb(255, 85, 136), "ready-made color picker previews the selected accent live");
                colorDialog.DialogResult = false;
            });
            Check(Appearance.Accent == previousAccent, "cancelling color selection restores the previous accent");
            WithAccentDialog(dialog, colorDialog =>
            {
                FindUi<ModernWpf.Controls.ColorPicker>(colorDialog, "AccentColorPicker").Color = System.Windows.Media.Color.FromRgb(255, 85, 136);
                FindUi<Button>(colorDialog, "ApplyAccentColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Check(Appearance.Accent == System.Windows.Media.Color.FromRgb(255, 85, 136), "applying the modal picker preserves the chosen color");
            WithAccentDialog(dialog, colorDialog =>
            {
                Appearance.TryColor(original.AccentColor, out var originalColor);
                FindUi<ModernWpf.Controls.ColorPicker>(colorDialog, "AccentColorPicker").Color = originalColor;
                colorDialog.DialogResult = true;
            });
            Switch(dialog, "UseSystemAccent").IsChecked = original.UseSystemAccent;
            theme.SelectedIndex = original.Theme == "light" ? 1 : original.Theme == "dark" ? 2 : 0;
            var soundControls = SettingsControls(dialog).OfType<ComboBox>().ToDictionary(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c));
            soundControls["TimerSound"].SelectedIndex = 0; soundControls["AlarmSound"].SelectedIndex = 3; Pump(450);
            Check(Settings.Load().TimerSound == "none" && Settings.Load().AlarmSound == "bell", "timer and alarm sounds can be selected and saved independently");
            soundControls["TimerSound"].SelectedIndex = original.TimerSound == "system" ? 1 : 0; soundControls["AlarmSound"].SelectedIndex = original.AlarmSound == "system" ? 1 : 0;
        });
        var sort = (Button)dock.FindName("SortButton"); sort.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(100);
        Check(sort.ContextMenu!.IsOpen && sort.ContextMenu.Items.Count == 5, "compact sort button opens the five sorting choices");
        sort.ContextMenu.Items.OfType<MenuItem>().ElementAt(1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); sort.ContextMenu.IsOpen = false; Pump(100);
        var titles = ((StackPanel)dock.FindName("Entries")).Children.OfType<Button>().Select(b => (DockEntry)b.Tag).Where(i => i.Pin is null).Select(i => i.Title).ToArray();
        Check(titles.SequenceEqual(titles.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase)), "title sort updates only unpinned window rows");
        sort.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); sort.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); sort.ContextMenu.IsOpen = false;
        Exception? failure = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            timer.Stop(); var dialog = Application.Current.Windows.OfType<RemindersWindow>().Single();
            try
            {
                Check(!Native.IsWindowEnabled(new System.Windows.Interop.WindowInteropHelper(dock).Handle), "clock opens a modal timer and alarm manager");
                FindUi<Button>(dialog, "ReminderTab2").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50);
                var input = FindUi<CommandTextBox>(dialog, "ReminderPhrase");
                int before = Settings.Load().Reminders.Count;
                input.Text = "Timer for 20 minutes"; PressEnter(input);
                input.Text = "Будильник на 8:30"; PressEnter(input); Pump(100);
                Check(Settings.Load().Reminders.Count == before + 2 && ((ScrollViewer)dock.FindName("ReminderScroller")).Visibility == Visibility.Visible && ((StackPanel)dock.FindName("ReminderEntries")).Children.OfType<DockReminderCard>().Count() == before + 2, "each saved timer and alarm has its own individual dock row");
                CheckTimerControls(dialog, dock, input);
                for (int i = 0; i < 2; i++) FindUi<Button>(dialog, "CancelReminder:" + Settings.Load().Reminders.Last().Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Settings.Load().Reminders.Count == before, "individual reminders can be cancelled without affecting others");
            }
            catch (Exception e) { failure = e; }
            finally { dialog.Close(); }
        }; timer.Start();
        ((Button)dock.FindName("ClockPanel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); timer.Stop(); if (failure is not null) throw failure;
        CheckNewInterface(dock);
        CheckConfigurableLayout();
        CheckVersion09Ui();
        CheckFooterLayout();
    }

    private static void WithAccentDialog(SettingsWindow owner, Action<AccentColorDialog> action)
    {
        Exception? failure = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) =>
        {
            timer.Stop(); var dialog = Application.Current.Windows.OfType<AccentColorDialog>().Single();
            try { action(dialog); } catch (Exception e) { failure = e; }
            finally { if (dialog.IsVisible) dialog.Close(); }
        };
        timer.Start(); FindUi<Button>(owner, "ChooseAccentColor").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); timer.Stop();
        if (failure is not null) throw failure;
    }
    private static IEnumerable<DependencyObject> UiTree(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in UiTree(System.Windows.Media.VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private static T FindUi<T>(DependencyObject root, string id) where T : DependencyObject => UiTree(root).OfType<T>().Single(c => System.Windows.Automation.AutomationProperties.GetAutomationId(c) == id);
    private static void PressEnter(TextBox field)
    {
        field.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(field)!, Environment.TickCount, System.Windows.Input.Key.Enter) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
    }

    private static void CheckPauseRepeatAndGrammar()
    {
        var now = DateTimeOffset.Now;
        var timer = new Reminder { Due = now.AddMinutes(20) };
        Check(timer.Pause(now.AddMinutes(3)) && timer.PausedRemaining == TimeSpan.FromMinutes(17), "pausing freezes the exact remaining timer duration");
        var restored = JsonSerializer.Deserialize<Reminder>(JsonSerializer.Serialize(timer))!;
        Check(restored.Paused && ReminderParser.TakeDue(new[] { restored }, now.AddDays(5)).Count == 0 && !restored.Fired, "paused timers survive restart and never fire while paused");
        Check(restored.Resume(now.AddDays(5)) && !restored.Paused && restored.Due == now.AddDays(5).AddMinutes(17), "resume starts from the saved remainder after a long pause");
        Check(!new Reminder { Due = now.AddSeconds(-1) }.Pause(now) && !new Reminder { Due = now.AddMinutes(1), Fired = true }.Pause(now), "expired and delivered timers cannot be paused");
        var sunday = new DateTimeOffset(new DateTime(2026, 11, 29, 10, 15, 0));
        var weekly = new Reminder { Kind = "alarm", Due = new DateTimeOffset(new DateTime(2026, 11, 29, 8, 0, 0)) };
        int days = (1 << (int)DayOfWeek.Monday) | (1 << (int)DayOfWeek.Friday);
        weekly.SetRepeatDays(days, sunday);
        Check(weekly.Due.LocalDateTime.DayOfWeek == DayOfWeek.Monday && weekly.Due.LocalDateTime.Hour == 8, "weekly alarm chooses the next selected weekday at its original local time");
        var monday = weekly.Due; var alerts = ReminderParser.TakeDue(new[] { weekly }, monday.AddSeconds(1));
        Check(alerts.Count == 1 && alerts[0].Due == monday && weekly.Due.LocalDateTime.DayOfWeek == DayOfWeek.Friday && !weekly.Fired, "repeating alarm reports the fired time and advances to the next selected day");
        var late = weekly.Due.AddDays(15); alerts = ReminderParser.TakeDue(new[] { weekly }, late);
        Check(alerts.Count == 1 && weekly.Due > late && ReminderParser.TakeDue(new[] { weekly }, late).Count == 0, "missed weekly occurrences produce one alert and skip directly to the next future occurrence");
        var weeklyRestored = JsonSerializer.Deserialize<Reminder>(JsonSerializer.Serialize(weekly))!;
        Check(weeklyRestored.RepeatDays == days && weeklyRestored.AlarmHour == 8 && weeklyRestored.Due == weekly.Due, "weekday choices and alarm time persist across restart");
        weekly.SetRepeatDays(0, sunday);
        Check(weekly.RepeatDays == 0 && weekly.Due > sunday && weekly.Due < sunday.AddDays(1), "clearing weekdays converts an alarm back to one time");
        var commands = new[] { "Установи таймер на 20 минут", "Таймер на 1 час и 30 минут", "Таймер через 2 часа", "Установи таймер через 1 час и 30 минут", "Set a timer for 1 hour 20 minutes 10 seconds", "Timer for 0.5 minutes", "Будильник на 8 часов", "Set an alarm at 8:30 pm" };
        Check(commands.All(command => Enumerable.Range(0, command.Length + 1).All(n => ReminderCommands.IsAllowedPrefix(command[..n])) && ReminderParser.TryParse(command, now, out _)), "every typed prefix of valid Russian and English commands is allowed");
        Check(new[] { "bananas", "timer for bananas", "timer 20 alarm", "alarm for 8", "alarm at 25", "alarm at 8:6", "timer for 20 minutes garbage", "please timer for 20 minutes", "timer for 1 minute 2 hours", "timer for 9000 hours" }.All(command => !ReminderCommands.IsAllowedPrefix(command) && !ReminderParser.TryParse(command, now, out _)), "wrong words, wrong positions, invalid times and excess durations are rejected");
        Check(!ReminderParser.TryParse("timer for 2", now, out _) && ReminderCommands.IsAllowedPrefix("timer for 2"), "an unfinished command can be typed but cannot create a reminder");
    }

    private static void CheckTimerControls(RemindersWindow dialog, MainWindow dock, CommandTextBox input)
    {
        foreach (var (tab, id) in new[] { (0, "TimerMinutes"), (1, "AlarmTime"), (2, "ReminderPhrase") })
        {
            FindUi<Button>(dialog, "ReminderTab" + tab).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
            var field = FindUi<TextBox>(dialog, id); field.ApplyTemplate(); field.Focus(); Pump(30);
            var surface = (Border)field.Template.FindName("InputSurface", field); var underline = (Border)field.Template.FindName("InputUnderline", field);
            Check(surface.CornerRadius.TopLeft == 4 && underline.Height == 2 && ReferenceEquals(underline.Background, Appearance.Brush("AccentBrush")), id + " uses the rounded WinUI-style field with focused accent underline");
        }
        input.Text = "Timer for 20 minutes";
        input.AppendText(" garbage");
        Check(input.Text == "Timer for 20 minutes", "unsupported text is rejected without appearing in the command field");
        input.SelectAll();
        var composition = new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, input, "bananas");
        var typing = new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, composition) { RoutedEvent = System.Windows.Input.TextCompositionManager.PreviewTextInputEvent };
        input.RaiseEvent(typing); Check(typing.Handled, "invalid keyboard composition is blocked before insertion");
        var paste = new DataObjectPastingEventArgs(new DataObject(DataFormats.UnicodeText, "timer for 20 bananas"), false, DataFormats.UnicodeText) { RoutedEvent = DataObject.PastingEvent };
        input.RaiseEvent(paste); Check(paste.CommandCancelled, "invalid clipboard text is blocked before insertion"); input.Clear();
        var item = Settings.Load().Reminders.Last(r => r.Kind == "timer");
        FindUi<Button>(dialog, "PauseReminder:" + item.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var frozen = Settings.Load().Reminders.Single(r => r.Id == item.Id);
        Pump(150);
        Check(frozen.Paused && Settings.Load().Reminders.Single(r => r.Id == item.Id).PausedRemaining == frozen.PausedRemaining, "timer card pauses and saves its frozen remaining time");
        FindUi<Button>(dialog, "PauseReminder:" + item.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(!Settings.Load().Reminders.Single(r => r.Id == item.Id).Paused, "timer card resumes its own paused timer");
        FindUi<Button>(dialog, "ReminderTab1").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50);
        FindUi<System.Windows.Controls.Primitives.ToggleButton>(dialog, "NewAlarmDay1").IsChecked = true;
        FindUi<System.Windows.Controls.Primitives.ToggleButton>(dialog, "NewAlarmDay5").IsChecked = true;
        FindUi<Button>(dialog, "AddAlarm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(50);
        var alarm = Settings.Load().Reminders.Last();
        Check(alarm.Kind == "alarm" && alarm.RepeatDays == 34, "alarm form creates a repeating Monday and Friday alarm");
        FindUi<System.Windows.Controls.Primitives.ToggleButton>(dialog, "RepeatDay:" + alarm.Id + ":1").IsChecked = false;
        Check(Settings.Load().Reminders.Last().RepeatDays == 32 && Settings.Load().Reminders.Last().Due.LocalDateTime.DayOfWeek == DayOfWeek.Friday, "existing alarm weekdays can be edited on its card");
        FindUi<Button>(dialog, "CancelReminder:" + alarm.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void CheckFooterLayout()
    {
        var original = Settings.Load();
        var enlarged = Settings.Load(); enlarged.ShowClock = true; enlarged.ClockFontSize = 192; enlarged.DateFontSize = 64;
        var timer = new Reminder { Due = DateTimeOffset.Now.AddHours(1) };
        var alarm = new Reminder { Kind = "alarm", Due = DateTimeOffset.Now.AddMinutes(30) };
        enlarged.Reminders.Add(timer); enlarged.Reminders.Add(alarm); enlarged.Save();
        var fresh = new MainWindow(Array.Empty<string>());
        try
        {
            fresh.Show(); Pump(200); fresh.UpdateLayout();
            var summary = (ScrollViewer)fresh.FindName("ReminderScroller"); var clock = (Button)fresh.FindName("ClockPanel");
            summary.BringIntoView(); Pump(50); fresh.UpdateLayout();
            double bottom = summary.TranslatePoint(new Point(0, summary.ActualHeight), fresh).Y;
            Check(summary.IsVisible && bottom <= fresh.ActualHeight - 24 && clock.ActualHeight > 160, "large clock, date and reminder card retain safe bottom padding when scrolled into view");
            Check(clock.Template.Triggers.Count == 0 && ((Border)System.Windows.Media.VisualTreeHelper.GetChild(clock, 0)).BorderThickness == new Thickness(0), "clock has no outline or hover background");
            Check(UiTree(summary).OfType<TextBlock>().Where(t => t.Text.Length > 0).All(t => ReferenceEquals(t.Foreground, ((TextBlock)fresh.FindName("ClockDate")).Foreground)), "dock reminder text uses the same muted color as the date");
            var timerCard = FindUi<DockReminderCard>(fresh, "DockReminder:" + timer.Id);
            var alarmCard = FindUi<DockReminderCard>(fresh, "DockReminder:" + alarm.Id);
            var pause = FindUi<Button>(fresh, "DockPauseReminder:" + timer.Id);
            var cancel = FindUi<Button>(fresh, "DockCancelReminder:" + alarm.Id);
            SetCursorPos(1700, 500); Pump(80);
            Check(!pause.IsVisible && !cancel.IsVisible, "dock reminder actions stay hidden until their card is hovered");
            timerCard.BringIntoView(); Pump(50); var position = timerCard.PointToScreen(new Point(12, 12)); SetCursorPos((int)position.X, (int)position.Y); Pump(100);
            Check(pause.IsVisible, "hovering a timer card reveals its inline controls");
            pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Settings.Load().Reminders.Single(r => r.Id == timer.Id).Paused && !Application.Current.Windows.OfType<RemindersWindow>().Any(), "dock pause saves the timer without opening the modal manager");
            pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!Settings.Load().Reminders.Single(r => r.Id == timer.Id).Paused, "dock play control resumes a paused timer");
            string countdown = UiTree(alarmCard).OfType<TextBlock>().Single(t => t.Text.StartsWith(L.T("Через ", "In "), StringComparison.Ordinal)).Text;
            var countdownWait = Stopwatch.StartNew(); while (UiTree(alarmCard).OfType<TextBlock>().Single(t => t.Text.StartsWith(L.T("Через ", "In "), StringComparison.Ordinal)).Text == countdown && countdownWait.ElapsedMilliseconds < 3500) Pump(100);
            Check(UiTree(alarmCard).OfType<TextBlock>().Any(t => t.Text.StartsWith(L.T("Через ", "In "), StringComparison.Ordinal) && t.Text != countdown), "alarm card countdown updates live in the dock");
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Settings.Load().Reminders.All(r => r.Id != alarm.Id) && Settings.Load().Reminders.Any(r => r.Id == timer.Id), "inline cancellation removes only its own alarm");
            CheckSilentReminderDelivery();
        }
        finally { fresh.Close(); original.Save(); }
    }

    private static void CheckSilentReminderDelivery()
    {
        var notificationSettings = Settings.Load(); notificationSettings.TimerSound = notificationSettings.AlarmSound = "none";
        notificationSettings.Reminders = new() { new Reminder { Due = DateTimeOffset.Now.AddMilliseconds(300) } }; notificationSettings.Save();
        var dock = new MainWindow(Array.Empty<string>()); bool delivered = false;
        var watcher = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        watcher.Tick += (_, _) =>
        {
            var alert = Application.Current.Windows.OfType<ReminderAlertWindow>().FirstOrDefault(w => w.IsVisible);
            if (alert is null) return;
            delivered = Settings.Load().Reminders.Single().Fired; alert.Close(); watcher.Stop();
        };
        try { watcher.Start(); dock.Show(); Pump(2500); Check(delivered, "silent reminder uses a themed alert and records delivery without a system message-box sound"); }
        finally { watcher.Stop(); dock.Close(); }
    }

    private static void CheckSoundsAndRelativeCommands()
    {
        var now = DateTimeOffset.Now;
        Check(ReminderParser.TryParse("Установи таймер через 2 часа", now, out var item) && item!.Due == now.AddHours(2), "timer commands accept the Russian preposition cherez");
        Check(ReminderParser.TryParse("Таймер через 1 час 20 минут", now, out item) && item!.Due == now.AddMinutes(80), "relative timer commands support mixed hour and minute durations");
        var alarm = new Reminder { Kind = "alarm", Due = now.AddMinutes(20) };
        Check(alarm.Status(now).Contains("00:20:00", StringComparison.Ordinal), "alarm status includes the remaining duration beside its scheduled time");
        var wave = ReminderAudio.CreateWave("chime"); var bell = ReminderAudio.CreateWave("bell");
        Check(System.Text.Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" && BitConverter.ToInt32(wave, 4) == wave.Length - 8 && BitConverter.ToInt32(wave, 40) == wave.Length - 44 && !wave.SequenceEqual(bell), "built-in reminder tones are distinct valid PCM WAV assets");
        string directory = Path.Combine(Path.GetTempPath(), "ApexSound-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "custom.wav"); File.WriteAllBytes(path, wave);
            string imported = ReminderAudio.ImportWave(path); File.Delete(path);
            Check(imported.StartsWith("file:", StringComparison.Ordinal) && File.ReadAllBytes(imported[5..]).SequenceEqual(wave), "custom sound is copied independently of its source file");
            File.WriteAllBytes(path, new byte[44]); bool rejected = false;
            try { ReminderAudio.ImportWave(path); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected, "non-WAV data is rejected before saving a sound selection"); File.Delete(path);
        }
        finally { Directory.Delete(directory); }
    }
}
