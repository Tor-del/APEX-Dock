using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ApexDock;

internal sealed class QuickCommandWindow : Window
{
    private AdjustableGlass? glass;
    private readonly DispatcherTimer automatic = new() { Interval = TimeSpan.FromMilliseconds(1500) };
    public QuickCommandWindow(Settings settings, Action changed)
    {
        Title = L.T("Быстрая команда", "Quick command"); Width = 560; SizeToContent = SizeToContent.Height; ShowInTaskbar = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        var surface = new Border { Padding = new Thickness(24), CornerRadius = new CornerRadius(24), Background = Appearance.Brush("SurfaceBrush") }; Content = surface;
        var panel = new StackPanel(); surface.Child = panel;
        var heading = new Grid { Margin = new Thickness(0, 0, 0, 18) }; panel.Children.Add(heading);
        heading.Children.Add(new TextBlock { Text = Title, FontSize = 22, Foreground = Appearance.Brush("TextBrush") });
        var close = new Button { Content = Glyphs.Close(), Width = 28, Height = 28, HorizontalAlignment = HorizontalAlignment.Right, Style = (Style)FindResource("CloseButton") }; close.Click += (_, _) => Close(); heading.Children.Add(close);
        var input = new CommandTextBox { FontSize = 20, Padding = new Thickness(12), Tag = L.T("Таймер через 20 минут", "Timer for 20 minutes"), Margin = new Thickness(0, 0, 0, 12) };
        AutomationProperties.SetAutomationId(input, "QuickReminderPhrase"); panel.Children.Add(input);
        var hint = new TextBlock { Text = L.T("Команда создаст событие автоматически · Enter — сразу · Esc — закрыть", "Commands create reminders automatically · Enter — now · Esc — close"), FontSize = 12, Foreground = Appearance.Brush("MutedBrush"), TextWrapping = TextWrapping.Wrap }; panel.Children.Add(hint);
        void Create()
        {
            automatic.Stop(); if (!IsVisible || !ReminderParser.TryParse(input.Text, DateTimeOffset.Now, out var item)) return;
            item!.AssignDefaultName(DateTimeOffset.Now); settings.Reminders.Add(item); changed(); DialogResult = true;
        }
        input.TextChanged += (_, _) => { automatic.Stop(); if (ReminderParser.TryParse(input.Text, DateTimeOffset.Now, out _)) automatic.Start(); };
        automatic.Tick += (_, _) => Create();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { automatic.Stop(); e.Handled = true; Close(); } else if (e.Key == Key.Enter) { e.Handled = true; Create(); } };
        surface.PreviewMouseLeftButtonDown += (_, e) => { if (ReminderAlertWindow.CanDragFrom(e.OriginalSource as DependencyObject)) { e.Handled = true; DragMove(); } };
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        Loaded += (_, _) =>
        {
            glass = new AdjustableGlass(new WindowInteropHelper(this).Handle); UpdateGlass();
            if (Owner is not null)
            {
                var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(Owner).Handle).WorkingArea;
                Native.GetWindowRect(new WindowInteropHelper(this).Handle, out var bounds);
                Native.SetWindowPos(new WindowInteropHelper(this).Handle, -1, screen.Left + (screen.Width - bounds.Right + bounds.Left) / 2, screen.Top + (screen.Height - bounds.Bottom + bounds.Top) / 2, 0, 0, 0x1);
            }
            Dispatcher.BeginInvoke(() => { Activate(); input.Focus(); Keyboard.Focus(input); });
        };
        SizeChanged += (_, _) => UpdateGlass(); LocationChanged += (_, _) => UpdateGlass();
        Closed += (_, _) => { automatic.Stop(); glass?.Dispose(); };
        void UpdateGlass()
        {
            var rect = new Rect(0, 0, Math.Max(0, ActualWidth), Math.Max(0, ActualHeight));
            if (surface.Clip is not RectangleGeometry clip || clip.Rect != rect) surface.Clip = new RectangleGeometry(rect, 24, 24);
            if (glass?.Available != true) return;
            var tint = Color.FromArgb(1, Appearance.Surface.R, Appearance.Surface.G, Appearance.Surface.B);
            if (surface.Background is not SolidColorBrush current || current.Color != tint) surface.Background = new SolidColorBrush(tint);
            glass.Update(new WindowInteropHelper(this).Handle, settings);
        }
    }
}
