using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace ApexDock;

internal sealed class ReminderAlertWindow : Window
{
    private AdjustableGlass? glass;
    private readonly Border surface;
    public ReminderAlertWindow(IEnumerable<Reminder> reminders, Settings? display = null, Action<Reminder, TimeSpan, bool>? reschedule = null)
    {
        var settings = display ?? new Settings();
        Title = L.T("Время вышло", "Time is up"); Width = 470; SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 40); ResizeMode = ResizeMode.NoResize;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        surface = new Border { CornerRadius = new CornerRadius(24), Padding = new Thickness(24), Background = new SolidColorBrush(Appearance.Surface) }; Content = surface;
        var panel = new StackPanel(); surface.Child = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var header = new Grid { Margin = new Thickness(0, 0, 0, 20) };
        header.Children.Add(new TextBlock { Text = Title, FontSize = 24, Foreground = Appearance.Brush("TextBrush") });
        var close = new Button { Content = Glyphs.Close(), Style = (Style)FindResource("CloseButton"), Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Right }; close.Click += (_, _) => Close(); header.Children.Add(close);
        panel.Children.Add(header);
        surface.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount != 1 || !CanDragFrom(e.OriginalSource as DependencyObject)) return;
            e.Handled = true; DragMove();
        };
        int remaining = 0;
        foreach (var item in reminders)
        {
            remaining++;
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            row.Children.Add(new TextBlock { Text = item.Name, TextWrapping = TextWrapping.Wrap, FontSize = 18, Foreground = Appearance.Brush("TextBrush") });
            row.Children.Add(new TextBlock { Text = item.Due.LocalDateTime.ToString("t", L.Culture), Foreground = Appearance.Brush("MutedBrush"), Margin = new Thickness(0, 5, 0, 10) });
            if (item.Kind == "timer" && reschedule is not null)
            {
                TextBox? legacy = null;
                if (item.TimerDuration is null)
                {
                    row.Children.Add(new TextBlock { Text = L.T("Длительность повторения, мин.", "Repeat duration, minutes"), Foreground = Appearance.Brush("MutedBrush"), Margin = new Thickness(0, 0, 0, 5) });
                    legacy = new TextBox { Text = "10", Width = 110, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) }; row.Children.Add(legacy);
                }
                var actions = new StackPanel { Orientation = Orientation.Horizontal };
                var extend = new Button { Content = L.T("+10 минут", "+10 minutes"), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 8, 0), Focusable = true, IsTabStop = true };
                var repeat = new Button { Content = L.T("Повторить таймер", "Repeat timer"), Padding = new Thickness(12, 8, 12, 8), Focusable = true, IsTabStop = true };
                System.Windows.Automation.AutomationProperties.SetAutomationId(extend, "ExtendTimer:" + item.Id);
                System.Windows.Automation.AutomationProperties.SetAutomationId(repeat, "RepeatTimer:" + item.Id);
                void Apply(TimeSpan duration, bool keep) { reschedule(item, duration, keep); panel.Children.Remove(row); if (--remaining == 0) Close(); }
                extend.Click += (_, _) => Apply(TimeSpan.FromMinutes(10), true);
                repeat.Click += (_, _) =>
                {
                    var duration = item.TimerDuration;
                    if (duration is null && double.TryParse(legacy!.Text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double minutes) && minutes > 0 && minutes <= 525600) duration = TimeSpan.FromMinutes(minutes);
                    if (duration is not null) Apply(duration.Value, false);
                };
                actions.Children.Add(extend); actions.Children.Add(repeat); row.Children.Add(actions);
            }
            panel.Children.Add(row);
        }
        var done = new Button { Content = L.T("ОК", "OK"), Padding = new Thickness(18, 10, 18, 10), HorizontalAlignment = HorizontalAlignment.Right, IsDefault = true, IsCancel = true, Focusable = true, IsTabStop = true };
        done.Click += (_, _) => Close(); panel.Children.Add(done);
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        Loaded += (_, _) => { glass = new AdjustableGlass(new WindowInteropHelper(this).Handle); UpdateGlass(); };
        SizeChanged += (_, _) => UpdateGlass(); LocationChanged += (_, _) => UpdateGlass(); Closed += (_, _) => glass?.Dispose();
        void UpdateGlass()
        {
            var rect = new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight));
            if (surface.Clip is not RectangleGeometry clip || clip.Rect != rect) surface.Clip = new RectangleGeometry(rect, 24, 24);
            // A fully transparent layered-window pixel passes native mouse input through.
            // Keep an almost invisible hit surface over the separate Composition backdrop.
            if (glass?.Available == true)
            {
                var color = Color.FromArgb(1, Appearance.Surface.R, Appearance.Surface.G, Appearance.Surface.B);
                if (surface.Background is not SolidColorBrush current || current.Color != color) surface.Background = new SolidColorBrush(color);
                glass.Update(new WindowInteropHelper(this).Handle, settings);
            }
        }
    }
    internal static bool CanDragFrom(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is ButtonBase or TextBoxBase or ScrollBar or Thumb) return false;
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }
        return true;
    }
}
