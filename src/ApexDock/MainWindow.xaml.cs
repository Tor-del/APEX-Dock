using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace ApexDock;

public partial class MainWindow : Window
{
    private readonly Settings settings = Settings.Load();
    private readonly Dictionary<string, nint> assignments = new();
    private readonly Dictionary<string, Button> buttons = new();
    private readonly string[] arguments;
    private readonly DispatcherTimer reconcile = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private WindowsService windows = null!;
    private DesktopHost desktop = null!;
    private HwndSource source = null!;
    private nint hwnd;
    private nint hoverWindow;
    private bool dragging;
    private bool resizingHeight;
    private Native.Point heightPointer;
    private int heightStart;
    private Native.Point dragPointer;
    private Native.Rect dragBounds;
    private Forms.NotifyIcon? tray;
    private ContextMenu? trayMenu;
    private bool? lightTray;
    private DockClickTracker? clickTracker;
    private nint foregroundBeforeActivation;
    private long activationTime;
    private int regionWidth, regionHeight;
    private readonly DispatcherTimer clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool glassApplied;
    private AdjustableGlass? adjustableGlass;
    private AppBarReservation? appbar;
    private SettingsWindow? preferences;
    private RemindersWindow? remindersWindow;
    private QuickCommandWindow? quickCommand;
    private UpdateController? updates;
    private bool closing;
    private bool clockMouseClick;
    private readonly DispatcherTimer clockClickDelay = new() { Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime + 20) };
    private readonly Dictionary<string, DockReminderCard> reminderCards = new();
    private readonly DispatcherTimer reminderTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer saveDelay = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly List<nint> windowOrder = new();
    private readonly HashSet<nint> explicitlyUnpinned = new();
    private const string RowDragFormat = "ApexDock.RowOrder.v1";
    private readonly string dragToken = Guid.NewGuid().ToString("N");
    private string? rowDragKey;
    private DragPreviewWindow? dragPreview;
    private readonly Border rowGap = new() { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Margin = new Thickness(0, 2, 0, 2), AllowDrop = true };
    private Button? gapTarget;
    private bool gapAfter, gapPinned;
    private readonly DispatcherTimer gapDelay = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private (Button? Target, bool After, bool Pinned)? pendingGap;
    private InsertionAdorner? insertion;
    private AdornerLayer? insertionLayer;
    private bool displayedTitles;
    private bool displayedAges, displayedCloseButtons, displayedProcessNames;
    private readonly DispatcherTimer ageTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private double displayedIconSize, displayedPanelWidth;
    private string? displayedLayout;
    private double IconSize => Math.Clamp(settings.IconSize, 20, 96);
    private double IconCell => IconSize + 14;
    private double RowHeight => Math.Max(settings.ShowWindowTitles ? 54 : settings.ShowWindowAge ? IconCell + 26 : 40, IconSize + 30);

    public MainWindow(string[] arguments)
    {
        this.arguments = arguments;
        Appearance.Apply(settings);
        InitializeComponent();
        SettingsButton.ToolTip = L.T("Настройки…");
        SortButton.ToolTip = L.T("Сортировка окон", "Sort windows");
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
        Closing += (_, _) => { closing = true; updates?.Dispose(); appbar?.Dispose(); };
        ApplyDisplayMode();
        ContextMenu = BuildMenu();
        saveDelay.Tick += (_, _) => { saveDelay.Stop(); settings.Save(); };
        clockTimer.Tick += (_, _) => UpdateClock();
        ageTimer.Tick += (_, _) => UpdateWindowAges();
        reminderTimer.Tick += (_, _) => UpdateReminders(true);
        clockClickDelay.Tick += (_, _) => { clockClickDelay.Stop(); OnClockClick(this, new RoutedEventArgs()); };
        ClockPanel.PreviewMouseLeftButtonDown += (_, e) =>
        {
            clockMouseClick = e.ClickCount == 1;
            if (e.ClickCount < 2) return;
            clockClickDelay.Stop(); clockMouseClick = false; e.Handled = true; Dispatcher.BeginInvoke(OpenQuickCommand);
        };
        hoverTimer.Tick += (_, _) =>
        {
            hoverTimer.Stop();
            if (hoverWindow != 0) WindowsService.Activate(hoverWindow);
        };
        AutomationProperties.SetAutomationId(rowGap, "RowDropGap");
        gapDelay.Tick += (_, _) => { gapDelay.Stop(); var next = pendingGap; pendingGap = null; if (rowDragKey is not null && next is { } slot && CanMoveToGroup(slot.Pinned)) PlaceGap(slot.Target, slot.After, slot.Pinned); };
        PreviewDragOver += (_, e) => { dragPreview?.UpdatePosition(); if (IsRowDrag(e)) OnFreeDragOver(this, e); };
        PreviewDrop += (_, e) => { if (IsRowDrag(e)) OnFreeDrop(this, e); };
        Scroller.PreviewMouseWheel += (_, e) => { Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - e.Delta / 3.0); e.Handled = true; };
        Scroller.ScrollChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, Scroller)) Entries.FillHeight = settings.FlexibleSpacer ? e.ViewportHeight : 0;
            if (!ReferenceEquals(e.OriginalSource, Scroller) || !settings.StartFromBottom || e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0) return;
            double previousEnd = Math.Max(0, e.ExtentHeight - e.ExtentHeightChange - e.ViewportHeight + e.ViewportHeightChange);
            double previousOffset = e.VerticalOffset - e.VerticalChange;
            if (previousEnd - previousOffset < 2) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (IsLoaded && settings.StartFromBottom) Scroller.ScrollToEnd(); }));
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        hwnd = new WindowInteropHelper(this).Handle;
        source = HwndSource.FromHwnd(hwnd);
        // WPF draws the transparent UI; the separate Composition surface handles GPU blur.
        source.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        source.AddHook(WindowMessage);
        clickTracker = new DockClickTracker(hwnd);
        desktop = new DesktopHost(hwnd) { AlwaysOnTop = settings.AlwaysOnTop };
        windows = new WindowsService(Dispatcher);
        appbar = new AppBarReservation(() => Dispatcher.BeginInvoke(() => { if (!closing && !dragging) Position(settings.X, settings.Y); }));
        windows.Changed += Refresh;
    }

    private nint WindowMessage(nint window, int msg, nint wp, nint lp, ref bool handled)
    {
        if (msg == 0x21)
        {
            foregroundBeforeActivation = Native.GetForegroundWindow();
            activationTime = Environment.TickCount64;
            handled = true; return 3; // MA_NOACTIVATE
        }
        if (msg == 0x112 && (wp.ToInt64() & 0xFFF0) == 0xF020) handled = true; // SC_MINIMIZE
        return 0;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        bool attached = desktop.Attach();
        adjustableGlass = new AdjustableGlass(hwnd);
        ApplyGlass();
        ApplyClock();
        reminderTimer.Start(); UpdateReminders(false);
        Handle.ToolTip = attached ? L.T("Перетащите панель · слой рабочего стола") : L.T("Слой рабочего стола недоступен · обычное окно");
        Position(settings.X, settings.Y);
        Refresh();
        reconcile.Tick += (_, _) =>
        {
            if (!desktop.Attached && Native.IsWindow(hwnd)) desktop.Attach();
            if (!dragging) Refresh();
        };
        reconcile.Start();
        tray = new Forms.NotifyIcon { Text = "APEX Dock", Visible = true }; UpdateTrayIcon();
        updates = new UpdateController(settings, UpdateOwner);
        Activated += (_, _) => updates.TryPresent(); StateChanged += (_, _) => updates.TryPresent(); IsVisibleChanged += (_, _) => updates.TryPresent(); IsEnabledChanged += (_, _) => updates.TryPresent();
        tray.MouseUp += (_, e) => { if (e.Button == Forms.MouseButtons.Right) Dispatcher.Invoke(() =>
        {
            trayMenu ??= BuildTrayMenu(); trayMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; trayMenu.IsOpen = true; trayMenu.Focus();
        }); };
        if (arguments.Contains("--diagnose"))
        {
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += (_, _) => { timer.Stop(); Diagnostics(); Close(); };
            timer.Start();
        }
        else if (settings.FirstRun || arguments.Contains("--import-taskbar"))
        {
            Dispatcher.BeginInvoke(() =>
            {
                settings.Save(); // Mark first launch even when the user declines import.
                if (!settings.FirstRun || MessageBox.Show(this, L.T("Импортировать ярлыки с панели задач Windows?", "Import shortcuts from the Windows taskbar?"), "APEX Dock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                    Execute(OpenTaskbarImport);
                if (Application.Current is App) _ = updates.CheckAsync(false);
            });
        }
        else if (Application.Current is App) Dispatcher.BeginInvoke(() => _ = updates.CheckAsync(false));
    }

    private void UpdateTrayIcon()
    {
        if (tray is null) return; bool light = TrayGlyph.LightTaskbar(); if (lightTray == light) return;
        var previous = tray.Icon; tray.Icon = TrayGlyph.Create(light); previous?.Dispose(); lightTray = light;
    }
    private ContextMenu BuildTrayMenu()
    {
        var menu = new ContextMenu();
        void Add(string text, Action action) { var item = new MenuItem { Header = text, Icon = MenuIcons.For(text) }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        Add(L.T("Настройки…"), OpenSettings); Add(L.T("Вернуть на основной монитор"), () => Position(32, 140)); menu.Items.Add(new Separator()); Add(L.T("Выход"), Close); return menu;
    }
    private ContextMenu BuildMenu()
    {
        var menu = new ContextMenu();
        var appearance = new MenuItem { Header = L.T("Настройки…"), Icon = MenuIcons.For(L.T("Настройки…")) }; appearance.Click += (_, _) => OpenSettings();
        AutomationProperties.SetAutomationId(appearance, "OpenAppearance");
        var add = new MenuItem { Header = L.T("Добавить ярлык…"), Icon = MenuIcons.For(L.T("Добавить ярлык…")) }; add.Click += (_, _) => AddShortcut();
        var reset = new MenuItem { Header = L.T("Вернуть на основной монитор"), Icon = MenuIcons.For(L.T("Вернуть на основной монитор")) }; reset.Click += (_, _) => Position(32, 140);
        var quit = new MenuItem { Header = L.T("Выход"), Icon = MenuIcons.For(L.T("Выход")) }; quit.Click += (_, _) => Close();
        menu.Items.Add(appearance); menu.Items.Add(add); menu.Items.Add(reset); menu.Items.Add(new Separator()); menu.Items.Add(quit);
        return menu;
    }

    private void ToggleTitles()
    {
        settings.ShowWindowTitles = !settings.ShowWindowTitles;
        ApplyDisplayMode();
        foreach (var button in buttons.Values) button.Content = null;
        settings.Save(); Refresh(); Position(settings.X, settings.Y);
    }
    private void ApplyDisplayMode()
    {
        Topmost = settings.AlwaysOnTop;
        if (desktop is not null) desktop.AlwaysOnTop = settings.AlwaysOnTop;
        Width = Math.Max(Math.Clamp(settings.ShowWindowTitles ? settings.PanelWidth : settings.CompactPanelWidth, 80, 640), IconSize + (settings.ShowWindowTitles ? settings.ShowCloseButtons ? 88 : 60 : 40));
        if (displayedProcessNames != settings.ShowProcessName || displayedTitles != settings.ShowWindowTitles || displayedIconSize != IconSize || displayedPanelWidth != Width || displayedAges != settings.ShowWindowAge || displayedCloseButtons != settings.ShowCloseButtons)
        {
            foreach (var button in buttons.Values) button.Content = null;
            displayedTitles = settings.ShowWindowTitles;
            displayedIconSize = IconSize; displayedPanelWidth = Width;
            displayedProcessNames = settings.ShowProcessName; displayedAges = settings.ShowWindowAge; displayedCloseButtons = settings.ShowCloseButtons;
        }
        ageTimer.Interval = TimeSpan.FromSeconds(settings.IgnoreWindowAgeSeconds ? 60 : 1);
        if (settings.ShowWindowAge) ageTimer.Start(); else ageTimer.Stop();
        HeightGrip.Visibility = settings.HeightMode == "auto" ? Visibility.Collapsed : Visibility.Visible;
        Grip.Visibility = Width >= 140 ? Visibility.Visible : Visibility.Collapsed;
        ApplyClock();
    }

    private void OpenSettings()
    {
        if (preferences is not null) { preferences.Activate(); return; }
        preferences = new SettingsWindow(settings, PreviewSettings, () => Execute(OpenTaskbarImport), () => { if (Application.Current is App app) app.Restart(); }, updates, () => { if (Application.Current is App app) app.ResetAndRestart(); });
        preferences.Activated += (_, _) => updates?.TryPresent();
        preferences.Owner = this;
        preferences.Closed += (_, _) =>
        {
            preferences = null; saveDelay.Stop(); settings.Save();
            if (Native.IsWindow(hwnd)) Position(settings.X, settings.Y);
            Dispatcher.BeginInvoke(() => updates?.TryPresent());
        };
        preferences.Loaded += (_, _) =>
        {
        Native.GetWindowRect(hwnd, out var dockBounds);
        nint settingsHandle = new WindowInteropHelper(preferences).Handle;
        Native.GetWindowRect(settingsHandle, out var dialogBounds);
        var dockArea = new System.Drawing.Rectangle(dockBounds.Left, dockBounds.Top, dockBounds.Right - dockBounds.Left, dockBounds.Bottom - dockBounds.Top);
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(dockBounds.Left, dockBounds.Top));
        var area = screen.WorkingArea;
        int dialogWidth = dialogBounds.Right - dialogBounds.Left;
        int x = dockBounds.Right + 16;
        if (x + dialogWidth > area.Right) x = dockBounds.Left - dialogWidth - 16;
        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - dialogWidth));
        int y = Math.Clamp(dockBounds.Top, area.Top, Math.Max(area.Top, area.Bottom - (dialogBounds.Bottom - dialogBounds.Top)));
        if (new System.Drawing.Rectangle(x, y, dialogWidth, dialogBounds.Bottom - dialogBounds.Top).IntersectsWith(dockArea))
        {
            var alternate = Forms.Screen.AllScreens.FirstOrDefault(candidate => candidate.DeviceName != screen.DeviceName);
            if (alternate is not null)
            {
                area = alternate.WorkingArea;
                x = area.Left + Math.Max(0, (area.Width - dialogWidth) / 2);
                y = area.Top + 20;
            }
        }
        Native.SetWindowPos(settingsHandle, 0, x, y, 0, 0, 0x15);
        };
        preferences.ShowDialog();
    }
    private void PreviewSettings()
    {
        if (!settings.ReserveScreenEdge) appbar?.Release();
        var previousDark = Appearance.Dark; var previousAccent = Appearance.Accent; Appearance.Apply(settings);
        if (previousDark != Appearance.Dark || previousAccent != Appearance.Accent) foreach (var button in buttons.Values) button.Content = null;
        if (preferences is not null) Appearance.StyleWindow(preferences);
        ApplyDisplayMode(); ApplyGlass(); UpdateReminders(false); Refresh(); UpdateWindowAges(); UpdateTrayIcon(); Position(settings.X, settings.Y);
        saveDelay.Stop(); saveDelay.Start();
    }

    private void OpenTaskbarImport()
    {
        var dialog = new ImportWindow(TaskbarImporter.Discover()) { Owner = (Window?)preferences ?? this };
        if (dialog.ShowDialog() != true) return;
        var result = TaskbarImporter.Import(settings, dialog.Selected);
        settings.Save(); Refresh();
        string message = L.T($"Добавлено: {result.Added}. Уже закреплено: {result.Skipped}.", $"Added: {result.Added}. Already pinned: {result.Skipped}.");
        if (result.Errors.Count > 0) message += L.T("\n\nНе удалось импортировать:\n") + string.Join("\n", result.Errors);
        MessageBox.Show((Window?)preferences ?? this, message, L.T("Импорт с панели задач"), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateWindowAges()
    {
        if (!settings.ShowWindowAge || rowDragKey is not null) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var button in buttons.Values)
        {
            if (button.Tag is not DockEntry { Window: not null } item || button.Resources["AgeLabel"] is not TextBlock label) continue;
            string text = WindowAge.Format(item.Window, now, !settings.ShowWindowTitles, settings.IgnoreWindowAgeSeconds, settings.WindowAgeSource);
            if (label.Text != text) label.Text = text;
            label.ToolTip = WindowAge.Explanation(item.Window, settings.WindowAgeSource);
        }
    }

    private void ToggleGlass() { settings.GlassEnabled = !settings.GlassEnabled; ApplyGlass(); settings.Save(); }
    private void ApplyGlass()
    {
        if (hwnd == 0) return;
        bool previous = glassApplied;
        if (adjustableGlass?.Available == true)
        {
            GlassBackdrop.Apply(hwnd, false);
            glassApplied = settings.GlassEnabled;
            adjustableGlass.Update(hwnd, settings);
        }
        else glassApplied = GlassBackdrop.Apply(hwnd, settings.GlassEnabled) && settings.GlassEnabled;
        Background = glassApplied ? Brushes.Transparent : new SolidColorBrush(Appearance.Surface);
        SettingsButton.Foreground = Appearance.Brush("TextBrush");
        if (previous != glassApplied) Log.Write($"Glass requested={settings.GlassEnabled}, compositorAccepted={glassApplied}, adjustable={adjustableGlass?.Available}");
    }
    private void ToggleClock() { settings.ShowClock = !settings.ShowClock; ApplyDisplayMode(); settings.Save(); Refresh(); Position(settings.X, settings.Y); }
    private void ApplyClock()
    {
        ClockPanel.Visibility = settings.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        Footer.Visibility = FooterViewport.Visibility = settings.ShowClock ? Visibility.Visible : Visibility.Collapsed;
        ClockTime.FontSize = Math.Clamp(settings.ClockFontSize, 12, 192);
        ClockDate.FontSize = Math.Clamp(settings.DateFontSize, 8, 64);
        if (settings.ShowClock) { UpdateClock(); clockTimer.Start(); } else clockTimer.Stop();
    }
    private void UpdateClock()
    {
        // Read local time each tick so sleep, DST and manual time changes don't accumulate drift.
        var now = DateTime.Now;
        string time = now.ToString(settings.ShowClockSeconds ? "HH:mm:ss" : "HH:mm"); if (ClockTime.Text != time) ClockTime.Text = time;
        ClockDate.Text = now.ToString(settings.ShowWindowTitles ? "ddd, d MMM" : "dd.MM", L.Culture);
        ClockPanel.ToolTip = L.T("Таймеры и будильники", "Timers and alarms") + "\n" + now.ToString("D", L.Culture);
    }

    private void OnSystemPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        => Dispatcher.BeginInvoke(() => { if (IsLoaded && !closing && rowDragKey is null) PreviewSettings(); });

    private void OnSortClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var menu = new ContextMenu { PlacementTarget = SortButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var option in new[] { ("manual", L.T("Вручную", "Manual")), ("title", L.T("По названию", "By title")), ("app", L.T("По приложению", "By app")), ("newest", L.T("Сначала новые", "Newest first")), ("oldest", L.T("Сначала старые", "Oldest first")) })
        {
            var item = new MenuItem { Header = option.Item2, Icon = new TextBlock { Text = settings.WindowSort == option.Item1 ? "✓" : "", Foreground = Appearance.Brush("AccentBrush") } };
            item.Click += (_, _) => { settings.WindowSort = option.Item1; settings.Save(); Refresh(); }; menu.Items.Add(item);
        }
        SortButton.ContextMenu = menu; menu.IsOpen = true;
    }
    private void OnClockClick(object sender, RoutedEventArgs e)
    {
        if (e.RoutedEvent is not null) e.Handled = true;
        if (ReferenceEquals(sender, ClockPanel) && clockMouseClick) { clockMouseClick = false; clockClickDelay.Stop(); clockClickDelay.Start(); return; }
        if (remindersWindow is not null) { remindersWindow.Activate(); return; }
        remindersWindow = new RemindersWindow(settings, () => { UpdateReminders(false); Refresh(); }) { Owner = this };
        remindersWindow.Closed += (_, _) => { remindersWindow = null; Dispatcher.BeginInvoke(() => updates?.TryPresent()); };
        remindersWindow.ShowDialog();
    }
    private Window? UpdateOwner()
    {
        if (closing || !IsVisible || WindowState == WindowState.Minimized || quickCommand is not null || remindersWindow is not null || clockClickDelay.IsEnabled) return null;
        if (preferences is not null) return preferences.IsVisible && preferences.IsEnabled && Native.IsWindowEnabled(new WindowInteropHelper(preferences).Handle) ? preferences : null;
        return IsEnabled && Native.IsWindowEnabled(hwnd) ? this : null;
    }
    private void OpenQuickCommand()
    {
        if (closing || quickCommand is not null || remindersWindow is not null || preferences is not null) return;
        quickCommand = new QuickCommandWindow(settings, () => { settings.Save(); UpdateReminders(false); Refresh(); }) { Owner = this };
        try { quickCommand.ShowDialog(); } finally { quickCommand = null; updates?.TryPresent(); }
    }
    private void UpdateReminders(bool notify)
    {
        var now = DateTimeOffset.Now;
        var pending = settings.Reminders.ToList();
        ReminderScroller.Visibility = pending.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (string id in reminderCards.Keys.Where(id => pending.All(r => r.Id != id)).ToArray()) { ReminderEntries.Children.Remove(reminderCards[id]); reminderCards.Remove(id); }
        void Changed() { settings.Save(); UpdateReminders(false); Refresh(); }
        foreach (var reminder in pending)
        {
            if (!reminderCards.TryGetValue(reminder.Id, out var card))
            {
                card = new DockReminderCard(reminder, Changed, () => { settings.Reminders.Remove(reminder); Changed(); }, () => OnClockClick(this, new RoutedEventArgs()));
                reminderCards.Add(reminder.Id, card); ReminderEntries.Children.Add(card);
            }
            card.Update(now);
        }
        var orderedCards = (settings.StartFromBottom ? pending.AsEnumerable().Reverse() : pending).Select(r => reminderCards[r.Id]).ToArray();
        for (int i = 0; i < orderedCards.Length; i++)
            if (i >= ReminderEntries.Children.Count || !ReferenceEquals(ReminderEntries.Children[i], orderedCards[i])) { ReminderEntries.Children.Remove(orderedCards[i]); ReminderEntries.Children.Insert(i, orderedCards[i]); }
        ApplyClock();
        if (!notify) return;
        var due = ReminderParser.TakeDue(settings.Reminders, now);
        if (due.Count == 0) return;
        settings.Save(); using var audio = ReminderAudio.PlayNotifications(due, settings);
        new ReminderAlertWindow(due, settings, (item, duration, keep) =>
        {
            var original = settings.Reminders.FirstOrDefault(r => r.Id == item.Id); if (original is null) return;
            original.RearmTimer(duration, DateTimeOffset.Now, keep); audio.Acknowledge(item.Id); settings.Save(); UpdateReminders(false); Refresh();
        }) { Owner = (Window?)remindersWindow ?? (Window?)preferences ?? this }.ShowDialog();
    }

    private void Refresh()
    {
        if (rowDragKey is not null) return;
        var currentWindows = windows.Enumerate();
        var live = currentWindows.Select(w => w.Handle).ToHashSet();
        explicitlyUnpinned.RemoveWhere(handle => !live.Contains(handle));
        windowOrder.RemoveAll(handle => !live.Contains(handle));
        foreach (var window in currentWindows) if (!windowOrder.Contains(window.Handle)) windowOrder.Add(window.Handle);
        var items = DockModel.Compose(settings.Pins, currentWindows, assignments, explicitlyUnpinned);
        var windowRows = WindowSorting.Sort(items.Skip(settings.Pins.Count), settings.WindowSort, windowOrder);
        items.RemoveRange(settings.Pins.Count, items.Count - settings.Pins.Count);
        items.AddRange(windowRows);
        assignments.Clear();
        foreach (var item in items)
            if (item.Pin is not null && item.Window is not null) assignments[item.Pin.Id] = item.Window.Handle;
        var keys = new HashSet<string>(items.Select(i => i.Key));
        foreach (var key in buttons.Keys.Where(k => !keys.Contains(k)).ToList()) buttons.Remove(key);
        // Retain controls while updating metadata, so hover/drop does not break during window events.
        var pinned = new List<UIElement>(); var ordinary = new List<UIElement>();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (!buttons.TryGetValue(item.Key, out var button)) { button = MakeButton(item.Key); buttons[item.Key] = button; }
            UpdateButton(button, item);
            (item.Pin is not null ? pinned : ordinary).Add(button);
        }
        pinned.Add(DropZone); ordinary.Add(WindowDropZone);
        var sections = DockLayout.Order(settings.SectionOrder, settings.FlexibleSpacer);
        FlexibleGap.Visibility = settings.FlexibleSpacer ? Visibility.Visible : Visibility.Collapsed;
        Entries.StretchElement = settings.FlexibleSpacer ? FlexibleGap : null;
        Entries.FillHeight = settings.FlexibleSpacer ? Scroller.ViewportHeight : 0;
        var desired = new List<UIElement>();
        foreach (string section in sections)
        {
            if (section == "pinned") desired.AddRange(pinned);
            else if (section == "windows") desired.AddRange(ordinary);
            else desired.Add(section == "clock" ? FooterViewport : section == "spacer" ? FlexibleGap : ReminderScroller);
        }
        if (settings.StartFromBottom) desired.Reverse();
        var alignment = settings.StartFromBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Entries.VerticalAlignment = Scroller.VerticalContentAlignment = alignment;
        string layoutKey = string.Join(",", sections) + settings.StartFromBottom;
        bool layoutChanged = displayedLayout != layoutKey;
        bool stickToEnd = settings.StartFromBottom && Scroller.ScrollableHeight - Scroller.VerticalOffset < 2;
        displayedLayout = layoutKey;
        if (!Entries.Children.Cast<UIElement>().SequenceEqual(desired))
        {
            double offset = Scroller.VerticalOffset;
            // Move only controls whose order changed; never detach the current OLE drop target.
            for (int i = Entries.Children.Count - 1; i >= 0; i--)
                if (!desired.Contains(Entries.Children[i])) Entries.Children.RemoveAt(i);
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < Entries.Children.Count && ReferenceEquals(Entries.Children[i], desired[i])) continue;
                Entries.Children.Remove(desired[i]); Entries.Children.Insert(i, desired[i]);
            }
            Scroller.ScrollToVerticalOffset(offset);
            if (layoutChanged || stickToEnd) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (!IsLoaded) return; if (settings.StartFromBottom) Scroller.ScrollToEnd(); else Scroller.ScrollToTop(); }));
        }
        var screen = Forms.Screen.FromPoint(new System.Drawing.Point(settings.X, settings.Y));
        double scale = Math.Max(1, Native.GetDpiForWindow(hwnd) / 96.0);
        int screenHeight = settings.HeightMode == "auto" ? screen.WorkingArea.Height - 24 : screen.Bounds.Height;
        if (appbar?.Reserved is { } reserved) screenHeight = Math.Min(screenHeight, reserved.Height);
        Entries.InvalidateMeasure(); Entries.Measure(new Size(Math.Max(0, Width - 20), double.PositiveInfinity));
        double desiredHeight = PanelSizing.Height(settings, Entries.NaturalHeight + 87 + (settings.HeightMode == "auto" ? 0 : 10), screenHeight, scale);
        if (Math.Abs(Height - desiredHeight) > 1) { Height = desiredHeight; Position(settings.X, settings.Y); }
    }

    private Button MakeButton(string key)
    {
        var button = new Button { Height = 64, Margin = new Thickness(0, 2, 0, 2), AllowDrop = true, RenderTransformOrigin = new Point(.5, .5), RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } }, Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)) };
        nint? foregroundAtPress = null;
        long pressTime = 0;
        Native.Point pressPoint = default;
        bool dragArmed = false, suppressClick = false;
        AutomationProperties.SetAutomationId(button, key);
        button.ContextMenu = new ContextMenu();
        button.ContextMenuOpening += (_, _) => Execute(() => PopulateEntryMenu(button.ContextMenu, (DockEntry)button.Tag));
        button.Click += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, button)) return;
            Execute(() =>
            {
            if (suppressClick) return;
            var item = (DockEntry)button.Tag;
            nint? captured = Environment.TickCount64 - pressTime < 2000 ? foregroundAtPress : null;
            foregroundAtPress = null;
            if (item.Window is not null) windows.Toggle(item.Window.Handle, captured); else LaunchService.Launch(item);
            });
        };
        button.PreviewMouseDown += (_, e) =>
        {
            if (IsCloseControl(e.OriginalSource as DependencyObject, button)) return;
            if (e.ChangedButton == MouseButton.Left)
            {
                Native.GetCursorPos(out pressPoint); dragArmed = true; suppressClick = false;
                pressTime = Environment.TickCount64;
                foregroundAtPress = clickTracker?.TakeForeground() ?? (pressTime - activationTime < 500 ? foregroundBeforeActivation : Native.GetForegroundWindow());
                activationTime = 0;
                return;
            }
            if (e.ChangedButton != MouseButton.Middle) return;
            e.Handled = true;
            Execute(() => LaunchService.Launch((DockEntry)button.Tag));
        };
        button.PreviewMouseMove += (_, e) =>
        {
            if (!dragArmed || e.LeftButton != MouseButtonState.Pressed || rowDragKey is not null) return;
            if (!Native.GetCursorPos(out var point)) return;
            double scale = Math.Max(1, Native.GetDpiForWindow(hwnd) / 96.0);
            if (Math.Abs(point.X - pressPoint.X) < SystemParameters.MinimumHorizontalDragDistance * scale && Math.Abs(point.Y - pressPoint.Y) < SystemParameters.MinimumVerticalDragDistance * scale) return;
            dragArmed = false; suppressClick = true; foregroundAtPress = null;
            rowDragKey = ((DockEntry)button.Tag).Key;
            CancelHover(); button.ReleaseMouseCapture();
            var localPointer = button.PointFromScreen(new Point(pressPoint.X, pressPoint.Y));
            dragPreview = new DragPreviewWindow(button, this, localPointer); dragPreview.Show(); dragPreview.UpdatePosition();
            rowGap.Height = button.ActualHeight; rowGap.Background = new SolidColorBrush(Appearance.Accent with { A = 15 }); rowGap.BorderBrush = new SolidColorBrush(Appearance.Accent with { A = 80 });
            button.Visibility = Visibility.Collapsed; PlaceGap(button, false, ((DockEntry)button.Tag).Pin is not null);
            try { DragDrop.DoDragDrop(button, new DataObject(RowDragFormat, dragToken + "|" + rowDragKey), DragDropEffects.Move); }
            finally { gapDelay.Stop(); pendingGap = null; dragPreview?.Close(); dragPreview = null; Entries.Children.Remove(rowGap); button.Visibility = Visibility.Visible; rowDragKey = null; gapTarget = null; foreach (var row in buttons.Values) { var move = ((TransformGroup)row.RenderTransform).Children.OfType<TranslateTransform>().Single(); move.BeginAnimation(TranslateTransform.YProperty, null); move.Y = 0; } DropZone.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255)); ClearInsertion(); Refresh(); }
            e.Handled = true;
        };
        button.GiveFeedback += (_, _) => dragPreview?.UpdatePosition();
        button.QueryContinueDrag += (_, _) => dragPreview?.UpdatePosition();
        button.PreviewMouseUp += (_, _) => dragArmed = false;
        button.MouseEnter += (_, _) => { if (!settings.ShowWindowTitles && rowDragKey is null) Animate(button, 1.04); };
        button.MouseLeave += (_, _) => { if (!settings.ShowWindowTitles && rowDragKey is null) Animate(button, 1); };
        button.DragOver += (_, e) =>
        {
            var item = (DockEntry)button.Tag;
            if (IsRowDrag(e))
            {
                bool valid = CanMoveToGroup(item.Pin is not null);
                e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None;
                if (valid) ShowInsertion(button, e.GetPosition(button).Y > button.ActualHeight / 2); else ClearInsertion();
                ScrollDuringDrag(e); e.Handled = true; return;
            }
            e.Effects = HasFiles(e) && item.Executable is not null ? CopyEffect(e) : DragDropEffects.None;
            ScrollDuringDrag(e);
            if (HasFiles(e) && item.Window is not null && hoverWindow != item.Window.Handle)
            {
                hoverWindow = item.Window.Handle; hoverTimer.Stop(); hoverTimer.Start();
            }
            e.Handled = true;
        };
        button.DragLeave += (_, _) => { CancelHover(); ClearInsertion(); };
        button.Drop += (_, e) =>
        {
            CancelHover();
            var item = (DockEntry)button.Tag;
            if (IsRowDrag(e))
            {
                bool valid = CanMoveToGroup(item.Pin is not null);
                if (valid) Execute(() => ReorderRow(item, e.GetPosition(button).Y > button.ActualHeight / 2, item.Pin is not null));
                e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None;
                ClearInsertion(); e.Handled = true; return;
            }
            e.Effects = DragDropEffects.None;
            if (HasFiles(e) && item.Executable is not null && CopyEffect(e) != DragDropEffects.None)
                Execute(() => { LaunchService.Launch(item, (string[])e.Data.GetData(DataFormats.FileDrop)); e.Effects = CopyEffect(e); });
            e.Handled = true;
        };
        return button;
    }

    private void UpdateButton(Button button, DockEntry item)
    {
        var old = button.Tag as DockEntry;
        button.Tag = item;
        AutomationProperties.SetName(button, item.Title);
        bool active = item.Window is not null && Native.GetForegroundWindow() == item.Window.Handle;
        bool minimized = item.Window is not null && Native.IsIconic(item.Window.Handle);
        active = active && !minimized;
        string state = item.Window is null ? L.T("Ярлык") : minimized ? L.T("Свёрнуто") : active ? L.T("Активно") : L.T("Открыто");
        if (button.Resources["DockWindowState"] as string != state) button.Resources["DockWindowState"] = state;
        AutomationProperties.SetHelpText(button, state);
        button.ToolTip = item.Title + (item.Window is not null ? L.T("\nКлик: показать/свернуть · колесо: новый запуск\nУдержание файла: показать окно") : L.T("\nКлик: запустить")) + (item.Executable is not null ? L.T("\nОтпустить файл: открыть через приложение") : "");
        var rowColor = active ? Appearance.Accent with { A = 40 } : Appearance.Dark ? Color.FromArgb(12, 255, 255, 255) : Color.FromArgb(12, 20, 40, 60);
        if (button.Background is not SolidColorBrush rowBrush || rowBrush.Color != rowColor) button.Background = new SolidColorBrush(rowColor);
        button.Width = Width - 24;
        button.Height = RowHeight;
        if (old?.Window?.Handle != item.Window?.Handle || old?.Executable != item.Executable || old?.Title != item.Title || button.Content is null)
        {
            button.Resources.Remove("AgeLabel");
            var grid = new Grid { Width = settings.ShowWindowTitles ? button.Width - 20 : IconCell, Height = Math.Max(44, IconCell) + (!settings.ShowWindowTitles && settings.ShowWindowAge && item.Window is not null ? 16 : 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(IconCell) });
            if (settings.ShowWindowTitles) grid.ColumnDefinitions.Add(new ColumnDefinition());
            if (!settings.ShowWindowTitles && settings.ShowWindowAge && item.Window is not null)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(44, IconCell)) });
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            }
            var iconBox = new Grid { Width = IconCell, Height = IconCell };
            var icon = LaunchService.Icon(item.Executable ?? item.Pin?.LaunchPath);
            if (icon is not null) iconBox.Children.Add(new Image { Source = icon, Width = IconSize, Height = IconSize, Opacity = minimized ? .65 : 1 });
            else iconBox.Children.Add(new TextBlock { Text = item.Title[..1].ToUpperInvariant(), FontSize = IconSize * .68, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
            if (item.Window is not null) iconBox.Children.Add(new Border { Width = 3, Height = active ? 22 : 14, Visibility = minimized ? Visibility.Collapsed : Visibility.Visible, CornerRadius = new CornerRadius(2), Background = active ? Appearance.Brush("AccentBrush") : Appearance.Brush("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            grid.Children.Add(iconBox);
            if (settings.ShowWindowTitles)
            {
                var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(11, 0, 3, 0) };
                labels.Children.Add(new TextBlock { Text = item.Title, FontFamily = new FontFamily("Segoe UI Variable Text"), FontSize = 13, FontWeight = FontWeights.Medium, Foreground = Appearance.Brush("TextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                string caption = item.Window is null ? L.T("Ярлык") : item.Executable is null ? "" : Path.GetFileNameWithoutExtension(item.Executable);
                var details = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                details.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                bool showName = item.Window is null || settings.ShowProcessName;
                if (showName && caption.Length > 0)
                    details.Children.Add(new TextBlock { Text = caption, FontSize = 10.5, Foreground = Appearance.Brush("MutedBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                if (settings.ShowWindowAge && item.Window is not null)
                {
                    var age = new TextBlock { FontSize = 10.5, Foreground = Appearance.Brush("MutedBrush"), Margin = new Thickness(showName && caption.Length > 0 ? 8 : 0, 0, 0, 0) };
                    Grid.SetColumn(age, 1); details.Children.Add(age); button.Resources["AgeLabel"] = age;
                }
                if (details.Children.Count > 0) labels.Children.Add(details);
                Grid.SetColumn(labels, 1); grid.Children.Add(labels);
                if (settings.ShowCloseButtons && item.Window is not null)
                {
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
                    var close = new Button { Width = 24, Height = 24, Content = Glyphs.Close(), Style = (Style)FindResource("CloseButton"), ToolTip = L.T("Закрыть окно · средний клик: завершить процесс", "Close window · middle click: end process") };
                    close.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("IsMouseOver") { Source = button, Converter = new BooleanToVisibilityConverter(), FallbackValue = Visibility.Collapsed });
                    AutomationProperties.SetAutomationId(close, "CloseWindowButton"); AutomationProperties.SetName(close, L.T("Закрыть окно"));
                    close.Click += (_, e) => { e.Handled = true; Execute(() => { if (button.Tag is DockEntry { Window: not null } current) WindowActions.Send(WindowActions.Capture(current.Window.Handle), WindowActions.Close); }); };
                    close.PreviewMouseDown += (_, e) => { if (e.ChangedButton != MouseButton.Middle) return; e.Handled = true; Execute(() => { if (button.Tag is DockEntry { Window: not null } current) WindowActions.Terminate(WindowActions.Capture(current.Window.Handle)); }); };
                    Grid.SetColumn(close, 2); grid.Children.Add(close);
                }
            }
            else if (settings.ShowWindowAge && item.Window is not null)
            {
                var age = new TextBlock { FontSize = 9, Foreground = Appearance.Brush("MutedBrush"), HorizontalAlignment = HorizontalAlignment.Center };
                Grid.SetRow(age, 1); grid.Children.Add(age); button.Resources["AgeLabel"] = age;
            }
            button.Content = grid;
        }
        if (button.Content is Grid content && content.Children.OfType<Grid>().FirstOrDefault() is Grid currentIcon)
        {
            if (currentIcon.Children.OfType<Image>().FirstOrDefault() is Image image) image.Opacity = minimized ? .65 : 1;
            if (currentIcon.Children.OfType<Border>().FirstOrDefault() is Border indicator)
            {
                indicator.Visibility = minimized ? Visibility.Collapsed : Visibility.Visible;
                indicator.Height = active ? 22 : 14; indicator.Background = active ? Appearance.Brush("AccentBrush") : Appearance.Brush("MutedBrush");
            }
        }
        if (settings.ShowWindowAge && item.Window is not null && button.Resources["AgeLabel"] is TextBlock ageLabel)
        {
            string text = WindowAge.Format(item.Window, DateTimeOffset.UtcNow, !settings.ShowWindowTitles, settings.IgnoreWindowAgeSeconds, settings.WindowAgeSource);
            if (ageLabel.Text != text) ageLabel.Text = text;
            ageLabel.ToolTip = WindowAge.Explanation(item.Window, settings.WindowAgeSource);
        }
    }

    private static bool IsCloseControl(DependencyObject? source, Button row)
    {
        while (source is not null && source != row)
        {
            if (source is Button control && AutomationProperties.GetAutomationId(control) == "CloseWindowButton") return true;
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }
        return false;
    }

    private void PopulateEntryMenu(ContextMenu menu, DockEntry item)
    {
        menu.Items.Clear();
        void Add(string header, Action action, bool enabled = true, string? id = null)
        {
            var command = new MenuItem { Header = header, IsEnabled = enabled, Icon = MenuIcons.For(header) };
            if (header == L.T("Завершить процесс…")) command.Foreground = new SolidColorBrush(Color.FromRgb(255, 159, 169));
            if (id is not null) AutomationProperties.SetAutomationId(command, id);
            command.Click += (_, _) => Execute(action);
            menu.Items.Add(command);
        }
        if (item.Window is not null && Native.IsWindow(item.Window.Handle))
        {
            var target = WindowActions.Capture(item.Window.Handle);
            long style = Native.GetWindowLong(target.Window, -16).ToInt64();
            Add(L.T("Показать и активировать"), () => WindowActions.Activate(target));
            Add(L.T("Восстановить"), () => WindowActions.Send(target, WindowActions.Restore), Native.IsIconic(target.Window) || Native.IsZoomed(target.Window));
            Add(L.T("Свернуть"), () => WindowActions.Send(target, WindowActions.Minimize), (style & 0x20000) != 0 && !Native.IsIconic(target.Window));
            Add(L.T("Развернуть"), () => WindowActions.Send(target, WindowActions.Maximize), (style & 0x10000) != 0 && !Native.IsZoomed(target.Window));
            menu.Items.Add(new Separator());
            Add(L.T("Закрыть окно"), () => WindowActions.Send(target, WindowActions.Close), id: "CloseWindow");
            Add(L.T("Завершить процесс…"), () =>
            {
                string message = L.T($"Принудительно завершить {target.ProcessName} (PID {target.ProcessId})?\n\nБудут закрыты все окна этого процесса. Несохранённые данные могут быть потеряны.", $"End {target.ProcessName} (PID {target.ProcessId})?\n\nAll windows belonging to this process will close. Unsaved changes may be lost.");
                if (MessageBox.Show(message, L.T("Завершить процесс"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                    WindowActions.Terminate(target);
            }, target.ProcessStarted is not null && target.ProcessId != Environment.ProcessId, "TerminateProcess");
            menu.Items.Add(new Separator());
        }
        Add(L.T("Запустить ещё раз"), () => LaunchService.Launch(item), item.Pin is not null || item.Executable is not null);
        if (item.Pin is not null)
            Add(L.T("Открепить ярлык"), () => { settings.Pins.RemoveAll(p => p.Id == item.Pin.Id); settings.Save(); Refresh(); });
        else if (item.Executable is not null)
        {
            var existing = settings.Pins.FirstOrDefault(p => DockModel.SameExecutable(p.Executable, item.Executable));
            if (existing is null) Add(L.T("Закрепить на панели"), () => AddPaths(new[] { item.Executable }), id: "PinWindow");
            else Add(L.T("Открепить приложение"), () => { settings.Pins.RemoveAll(p => p.Id == existing.Id); settings.Save(); Refresh(); });
        }
        // Keep panel preferences accessible from rows as well as from its handle and tray.
        menu.Items.Add(new Separator());
        Add(L.T("Настройки…"), OpenSettings, id: "OpenAppearance");
    }

    private static void Animate(Button button, double scale)
    {
        var animation = new DoubleAnimation(scale, TimeSpan.FromMilliseconds(120)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        var transform = ((TransformGroup)button.RenderTransform).Children.OfType<ScaleTransform>().Single();
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, animation); transform.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private static bool HasFiles(DragEventArgs e) => e.Data.GetDataPresent(DataFormats.FileDrop);
    private static DragDropEffects CopyEffect(DragEventArgs e) => (e.AllowedEffects & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
    private void CancelHover() { hoverTimer.Stop(); hoverWindow = 0; }
    private void Execute(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException)
        { Log.Write(e.ToString()); MessageBox.Show(e.Message, "APEX Dock", MessageBoxButton.OK, MessageBoxImage.Information); }
    }

    private void AddShortcut()
    {
        var dialog = new AddShortcutWindow { Owner = this };
        if (dialog.ShowDialog() != true) return;
        if (dialog.Files.Length > 0) { AddPaths(dialog.Files); return; }
        if (dialog.Shortcut is Pin pin && !settings.Pins.Any(p => string.Equals(p.LaunchPath, pin.LaunchPath, LaunchService.TryLink(pin.LaunchPath, out _) ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)))
        { settings.Pins.Add(pin); settings.Save(); Refresh(); }
    }
    private void AddPaths(string[] paths)
    {
        foreach (string path in paths) Execute(() =>
        {
            if (settings.Pins.Any(p => string.Equals(p.LaunchPath, path, StringComparison.OrdinalIgnoreCase))) return;
            settings.Pins.Add(LaunchService.CreatePin(path));
        });
        settings.Save(); Refresh();
    }
    private static bool CanPinFiles(DragEventArgs e) => HasFiles(e) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files
        && files.All(path => File.Exists(path) && Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".lnk" or ".url");
    private void OnFreeDragOver(object sender, DragEventArgs e)
    {
        if (IsRowDrag(e))
        {
            var edge = FreeInsertion(e);
            bool valid = edge.Valid && CanMoveToGroup(edge.Pinned);
            e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None;
            if (valid) QueueGap(edge.Button, edge.After, edge.Pinned); else ClearInsertion();
            DropZone.Background = new SolidColorBrush(valid && edge.Pinned ? Appearance.Accent with { A = 50 } : Color.FromArgb(1, 255, 255, 255));
            ScrollDuringDrag(e); e.Handled = true; return;
        }
        e.Effects = CanPinFiles(e) ? CopyEffect(e) : DragDropEffects.None;
        ScrollDuringDrag(e);
        DropZone.Background = new SolidColorBrush(e.Effects != DragDropEffects.None ? Appearance.Accent with { A = 50 } : Color.FromArgb(1, 255, 255, 255));
        e.Handled = true;
    }
    private void OnFreeDrop(object sender, DragEventArgs e)
    {
        CancelHover();
        if (IsRowDrag(e))
        {
            var edge = FreeInsertion(e); bool valid = edge.Valid && CanMoveToGroup(edge.Pinned);
            if (valid) Execute(() => ReorderRow(edge.Button?.Tag as DockEntry, edge.After, edge.Pinned));
            e.Effects = valid ? DragDropEffects.Move : DragDropEffects.None; ClearInsertion(); e.Handled = true; return;
        }
        e.Effects = DragDropEffects.None;
        if (CanPinFiles(e)) { AddPaths((string[])e.Data.GetData(DataFormats.FileDrop)); e.Effects = CopyEffect(e); }
        DropZone.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
        e.Handled = true;
    }
    private void OnFreeDragLeave(object sender, DragEventArgs e)
    {
        DropZone.Background = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255));
        var point = e.GetPosition(this); if (point.X < 0 || point.Y < 0 || point.X > ActualWidth || point.Y > ActualHeight) { gapDelay.Stop(); pendingGap = null; }
    }

    private bool IsRowDrag(DragEventArgs e) => rowDragKey is not null && e.Data.GetDataPresent(RowDragFormat, false)
        && e.Data.GetData(RowDragFormat, false) is string value && value == dragToken + "|" + rowDragKey;
    private bool CanMoveToGroup(bool pinned) => rowDragKey is not null && buttons.TryGetValue(rowDragKey, out var source)
        && (!pinned || ((DockEntry)source.Tag).Pin is not null || (((DockEntry)source.Tag).Executable is string exe && File.Exists(exe)));
    private (Button? Button, bool After, bool Pinned, bool Valid) FreeInsertion(DragEventArgs e)
    {
        double y = e.GetPosition(Entries).Y;
        if (rowGap.Parent is not null) { double top = VisualTreeHelper.GetOffset(rowGap).Y; if (y >= top && y <= top + rowGap.ActualHeight) return (gapTarget, gapAfter, gapPinned, true); }
        foreach (var block in new FrameworkElement[] { FooterViewport, ReminderScroller, FlexibleGap })
            if (block.IsVisible && y >= VisualTreeHelper.GetOffset(block).Y && y <= VisualTreeHelper.GetOffset(block).Y + block.ActualHeight) return (null, false, false, false);
        double Distance(bool pin)
        {
            var members = Entries.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible && (((DockEntry)b.Tag).Pin is not null) == pin).Cast<FrameworkElement>().Append(pin ? DropZone : WindowDropZone).ToArray();
            double top = members.Min(b => VisualTreeHelper.GetOffset(b).Y), bottom = members.Max(b => VisualTreeHelper.GetOffset(b).Y + b.ActualHeight);
            return y < top ? top - y : y > bottom ? y - bottom : 0;
        }
        bool pinned = Distance(true) < Distance(false);
        var group = Entries.Children.OfType<Button>().Where(button => button.Visibility == Visibility.Visible && (((DockEntry)button.Tag).Pin is not null) == pinned).ToList();
        foreach (var button in group)
            if (y < VisualTreeHelper.GetOffset(button).Y + button.ActualHeight / 2) return (button, settings.StartFromBottom, pinned, true);
        return (group.LastOrDefault(), !settings.StartFromBottom, pinned, true);
    }
    private void ReorderRow(DockEntry? target, bool after, bool pinned)
    {
        if (rowDragKey is null || !buttons.TryGetValue(rowDragKey, out var button)) return;
        var source = (DockEntry)button.Tag;
        if (pinned)
        {
            var pin = source.Pin;
            if (pin is null)
            {
                if (source.Executable is null || source.Window is null) return;
                pin = settings.Pins.FirstOrDefault(p => DockModel.SameExecutable(p.Executable, source.Executable));
                if (pin is null) { pin = LaunchService.CreatePin(source.Executable); settings.Pins.Add(pin); }
                explicitlyUnpinned.Remove(source.Window.Handle);
                assignments[pin.Id] = source.Window.Handle;
            }
            if (target?.Pin is not null) DockOrdering.Move(settings.Pins, pin, target.Pin, after);
            else { settings.Pins.Remove(pin); if (after) settings.Pins.Add(pin); else settings.Pins.Insert(0, pin); }
            settings.Save();
        }
        else
        {
            if (settings.WindowSort != "manual")
            {
                var manual = Entries.Children.OfType<Button>().Select(b => b.Tag).OfType<DockEntry>().Where(i => i.Pin is null && i.Window is not null).Select(i => i.Window!.Handle);
                windowOrder.Clear(); windowOrder.AddRange(settings.StartFromBottom ? manual.Reverse() : manual);
                settings.WindowSort = "manual"; settings.Save();
            }
            if (source.Pin is not null)
            {
                settings.Pins.Remove(source.Pin); settings.Save();
                if (source.Window is not null) explicitlyUnpinned.Add(source.Window.Handle);
            }
            if (source.Window is not null)
            {
                if (target?.Window is not null && target.Pin is null) DockOrdering.Move(windowOrder, source.Window.Handle, target.Window.Handle, after);
                else { windowOrder.Remove(source.Window.Handle); windowOrder.Add(source.Window.Handle); }
            }
        }
    }
    private void ShowInsertion(Button button, bool after) => QueueGap(button, after, ((DockEntry)button.Tag).Pin is not null);
    private void QueueGap(Button? target, bool after, bool pinned)
    {
        if (ReferenceEquals(target, gapTarget) && after == gapAfter && pinned == gapPinned) { gapDelay.Stop(); pendingGap = null; return; }
        var next = (target, after, pinned); if (pendingGap == next) return;
        pendingGap = next; gapDelay.Stop(); gapDelay.Start();
    }
    private void PlaceGap(Button? target, bool after, bool pinned)
    {
        if (rowGap.Parent is not null && ReferenceEquals(target, gapTarget) && gapAfter == after && gapPinned == pinned) return;
        var before = Entries.Children.OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToDictionary(b => b, b => b.TranslatePoint(new Point(), Entries).Y);
        Entries.Children.Remove(rowGap); gapTarget = target; gapAfter = after; gapPinned = pinned;
        int index = target is null ? Entries.Children.IndexOf(pinned ? DropZone : WindowDropZone) + (settings.StartFromBottom ? 1 : 0) : Entries.Children.IndexOf(target) + (after != settings.StartFromBottom ? 1 : 0);
        Entries.Children.Insert(Math.Clamp(index, 0, Entries.Children.Count), rowGap); Entries.UpdateLayout();
        foreach (var pair in before)
        {
            if (pair.Key.RenderTransform is not TransformGroup transforms) continue;
            var translate = transforms.Children.OfType<TranslateTransform>().Single();
            double destination = pair.Key.TranslatePoint(new Point(), Entries).Y - translate.Y;
            double delta = pair.Value - destination; translate.BeginAnimation(TranslateTransform.YProperty, null); translate.Y = 0;
            if (Math.Abs(delta) > 1) translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(delta, 0, TimeSpan.FromMilliseconds(120)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }, FillBehavior = FillBehavior.Stop });
        }
    }
    private void ClearInsertion()
    {
        gapDelay.Stop(); pendingGap = null;
        if (insertion is not null) insertionLayer?.Remove(insertion);
        insertion = null; insertionLayer = null;
    }
    private void ScrollDuringDrag(DragEventArgs e)
    {
        double y = e.GetPosition(Scroller).Y;
        if (y < 24) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - 10);
        else if (y > Scroller.ActualHeight - 24) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + 10);
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) { e.Handled = true; OpenSettings(); }
    private void OnHeightDown(object sender, MouseButtonEventArgs e)
    {
        if (settings.HeightMode == "auto" || !Native.GetCursorPos(out heightPointer) || !Native.GetWindowRect(hwnd, out var bounds)) return;
        heightStart = bounds.Bottom - bounds.Top; resizingHeight = HeightGrip.CaptureMouse(); e.Handled = true;
    }
    private void OnHeightMove(object sender, MouseEventArgs e)
    {
        if (!resizingHeight || e.LeftButton != MouseButtonState.Pressed || !Native.GetCursorPos(out var point)) return;
        var monitor = Forms.Screen.FromPoint(new System.Drawing.Point(settings.X, settings.Y));
        int pixels = Math.Clamp(heightStart + point.Y - heightPointer.Y, 180, Math.Max(180, monitor.Bounds.Height));
        if (settings.HeightMode == "percent") settings.PanelHeightPercent = pixels * 100.0 / monitor.Bounds.Height; else settings.FixedPanelHeight = pixels;
        Refresh(); Position(settings.X, settings.Y);
    }
    private void OnHeightUp(object sender, MouseButtonEventArgs e) { resizingHeight = false; HeightGrip.ReleaseMouseCapture(); settings.Save(); e.Handled = true; }
    private void OnHandleDown(object sender, MouseButtonEventArgs e)
    {
        if (!Native.GetCursorPos(out dragPointer) || !Native.GetWindowRect(hwnd, out dragBounds)) return;
        dragging = Handle.CaptureMouse(); appbar?.Release(); e.Handled = true;
    }
    private void OnHandleMove(object sender, MouseEventArgs e)
    {
        if (!dragging || !Native.GetCursorPos(out var point)) return;
        Position(dragBounds.Left + point.X - dragPointer.X, dragBounds.Top + point.Y - dragPointer.Y);
    }
    private void OnHandleUp(object sender, MouseButtonEventArgs e) { dragging = false; Handle.ReleaseMouseCapture(); Position(settings.X, settings.Y); settings.Save(); }
    private void OnHandleLostCapture(object sender, MouseEventArgs e) { dragging = false; if (!closing) Position(settings.X, settings.Y); settings.Save(); }
    private void Position(int x, int y)
    {
        var monitor = Forms.Screen.FromPoint(new System.Drawing.Point(x, y));
        var area = settings.HeightMode == "auto" ? appbar?.BaseArea(monitor) ?? monitor.WorkingArea : monitor.Bounds;
        double scale = Math.Max(1, Native.GetDpiForWindow(hwnd) / 96.0);
        int width = (int)Math.Round(Width * scale), height = (int)Math.Round(Height * scale);
        var strip = appbar?.Update(monitor, width, x, settings.ReserveScreenEdge && !dragging && !closing);
        if (strip is { } reserved)
        {
            area = reserved; x = reserved.Left;
            if (height > reserved.Height) { height = reserved.Height; Height = height / scale; }
        }
        else if (settings.HeightMode == "auto") area = AppBarReservation.WorkArea(monitor);
        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width));
        y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - height));
        settings.X = x; settings.Y = y;
        desktop.Move(x, y, width, height, !IsEnabled || preferences is not null || remindersWindow is not null);
        adjustableGlass?.Update(hwnd, settings);
        if (width != regionWidth || height != regionHeight)
        {
            Native.SetWindowRgn(hwnd, 0, true);
            GlassSurface.Clip = new RectangleGeometry(new Rect(0, 0, Width, Height), 24, 24);
            regionWidth = width; regionHeight = height;
        }
    }

    private void Diagnostics()
    {
        string? directory = Environment.GetEnvironmentVariable("APEX_DOCK_DIAGNOSTICS");
        if (string.IsNullOrWhiteSpace(directory)) directory = Path.Combine(AppContext.BaseDirectory, "diagnostics");
        Directory.CreateDirectory(directory);
        var snapshot = new { DesktopAttached = desktop.Attached, Window = hwnd.ToInt64(), Parent = Native.GetParent(hwnd).ToInt64(), Visible = Native.IsWindowVisible(hwnd), Minimized = Native.IsIconic(hwnd), Dpi = Native.GetDpiForWindow(hwnd), Windows = windows.Enumerate().Count, Pins = settings.Pins.Count, GlassEnabled = settings.GlassEnabled, GlassApplied = glassApplied, AdjustableGlass = adjustableGlass?.Available, Transparency = settings.GlassTransparency, Blur = settings.BlurAmount, Clock = settings.ShowClock, ClockFont = settings.ClockFontSize };
        File.WriteAllText(Path.Combine(directory, "status.json"), JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }));
        var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(this);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(Path.Combine(directory, "dock.png")); encoder.Save(stream);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        closing = true; updates?.Dispose(); appbar?.Dispose(); clockClickDelay.Stop(); quickCommand?.Close();
        gapDelay.Stop(); dragPreview?.Close(); ReminderAudio.Stop(); if (trayMenu is not null) trayMenu.IsOpen = false;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
        reminderTimer.Stop(); remindersWindow?.Close();
        preferences?.Close(); saveDelay.Stop(); adjustableGlass?.Dispose();
        CancelHover(); ageTimer.Stop(); clockTimer.Stop(); reconcile.Stop(); clickTracker?.Dispose(); windows?.Dispose(); source?.RemoveHook(WindowMessage);
        if (tray is not null) { tray.Visible = false; tray.Icon?.Dispose(); tray.ContextMenuStrip?.Dispose(); tray.Dispose(); }
        settings.Save();
    }
}
