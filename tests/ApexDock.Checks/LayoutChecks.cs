using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ApexDock;

internal static partial class Program
{
    private static void CheckConfigurableLayout()
    {
        string[] standard = { "pinned", "windows", "clock", "reminders" };
        Check(DockLayout.Order(null).SequenceEqual(standard) && DockLayout.Order(new[] { "clock", "clock", "unknown" }).SequenceEqual(new[] { "clock", "pinned", "windows", "reminders" }), "layout normalization restores missing sections and removes duplicate or unknown entries");
        Check(JsonSerializer.Deserialize<Settings>("{}")!.SectionOrder.SequenceEqual(standard) && !new Settings().StartFromBottom, "older settings keep the original section order and top start");
        var previous = Settings.Load();
        var options = new Settings { ShowClock = true, HeightMode = "pixels", FixedPanelHeight = 1000, Pins = { new Pin("layout-one", "First", "steam://rungameid/217490", null), new Pin("layout-two", "Second", "https://example.com/", null) }, Reminders = { new Reminder { Label = "First timer", Due = DateTimeOffset.Now.AddHours(1) }, new Reminder { Label = "Second timer", Due = DateTimeOffset.Now.AddHours(2) } } };
        options.Save(); var dock = new MainWindow(Array.Empty<string>());
        try
        {
            dock.Show(); Pump(150);
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var settings = (Settings)typeof(MainWindow).GetField("settings", flags)!.GetValue(dock)!;
            var apply = typeof(MainWindow).GetMethod("PreviewSettings", flags)!;
            var entries = (StackPanel)dock.FindName("Entries");
            string Block(UIElement element) => ReferenceEquals(element, dock.FindName("FooterViewport")) ? "clock" : ReferenceEquals(element, dock.FindName("ReminderScroller")) ? "reminders" : ReferenceEquals(element, dock.FindName("DropZone")) ? "pinned" : ReferenceEquals(element, dock.FindName("WindowDropZone")) ? "windows" : ((DockEntry)((Button)element).Tag).Pin is null ? "windows" : "pinned";
            IEnumerable<string[]> Permute(string[] rest) => rest.Length == 0 ? new[] { Array.Empty<string>() } : rest.SelectMany((value, index) => Permute(rest.Where((_, j) => j != index).ToArray()).Select(tail => new[] { value }.Concat(tail).ToArray()));
            int count = 0;
            foreach (var order in Permute(standard)) foreach (bool bottom in new[] { false, true })
            {
                settings.SectionOrder = order.ToList(); settings.StartFromBottom = bottom; apply.Invoke(dock, null); Pump(25);
                var expected = bottom ? order.Reverse() : order;
                var actual = entries.Children.Cast<UIElement>().Select(Block).ToArray();
                var runs = actual.Where((value, i) => i == 0 || actual[i - 1] != value);
                if (!runs.SequenceEqual(expected)) throw new Exception("Wrong section order: " + string.Join(",", order) + "; bottom=" + bottom);
                var pins = entries.Children.OfType<Button>().Select(b => ((DockEntry)b.Tag).Pin?.Id).Where(id => id is not null);
                if (!pins.SequenceEqual(bottom ? new[] { "layout-two", "layout-one" } : new[] { "layout-one", "layout-two" })) throw new Exception("Pinned order did not follow the column direction.");
                var reminders = ((StackPanel)dock.FindName("ReminderEntries")).Children.OfType<DockReminderCard>().Select(c => System.Windows.Automation.AutomationProperties.GetName(c));
                if (!reminders.SequenceEqual(bottom ? new[] { "Second timer", "First timer" } : new[] { "First timer", "Second timer" })) throw new Exception("Reminder order did not follow the column direction.");
                count++;
            }
            Check(count == 48, "all 24 block orders work in both directions with matching shortcut and reminder order");
            var scroller = (ScrollViewer)dock.FindName("Scroller");
            var last = entries.Children.OfType<FrameworkElement>().Last(e => e.Visibility == Visibility.Visible);
            double bottomEdge = last.PointToScreen(new Point(0, last.ActualHeight)).Y;
            double viewportEdge = scroller.PointToScreen(new Point(0, scroller.ActualHeight)).Y;
            Check(Math.Abs(bottomEdge - viewportEdge) < 2, "bottom-start column anchors its first logical elements to the bottom of the viewport");
            Pump(450); var saved = Settings.Load();
            Check(saved.StartFromBottom && saved.SectionOrder.SequenceEqual(settings.SectionOrder), "section order and bottom start save immediately");
            var fresh = new MainWindow(Array.Empty<string>()); fresh.Show(); Pump(100);
            try
            {
                var restored = (Settings)typeof(MainWindow).GetField("settings", flags)!.GetValue(fresh)!;
                Check(restored.StartFromBottom && restored.SectionOrder.SequenceEqual(settings.SectionOrder) && ((StackPanel)fresh.FindName("Entries")).VerticalAlignment == VerticalAlignment.Bottom, "a fresh dock restores the block order and bottom alignment");
            }
            finally { fresh.Close(); }
            WithSettings(dock, dialog =>
            {
                var nav = SettingsNav(dialog); nav.SelectedIndex = 3; Pump(50);
                var direction = FindUi<ComboBox>(dialog, "ColumnStart"); direction.SelectedIndex = 0; Pump(50);
                Check(entries.VerticalAlignment == VerticalAlignment.Top && !settings.StartFromBottom, "layout settings preview top-start alignment immediately");
                FindUi<Button>(dialog, "ResetDockLayout").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
                FindUi<Button>(dialog, "MoveSectionUp:clock").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
                Check(settings.SectionOrder.SequenceEqual(new[] { "pinned", "clock", "windows", "reminders" }), "section arrow changes only the selected block position live");
                FindUi<Button>(dialog, "ResetDockLayout").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Pump(30);
                Check(settings.SectionOrder.SequenceEqual(standard), "default-order button restores the standard layout");
            });
            settings.StartFromBottom = true; apply.Invoke(dock, null); Pump(80);
            settings.Reminders.Add(new Reminder { Label = "Added later", Due = DateTimeOffset.Now.AddHours(3) }); apply.Invoke(dock, null); Pump(80);
            settings.FixedPanelHeight = 800; apply.Invoke(dock, null); Pump(80);
            Check(Math.Abs(scroller.VerticalOffset - scroller.ScrollableHeight) < 2, "bottom-start column stays anchored when reminders are added and the viewport shrinks");
            settings.FixedPanelHeight = 1000; apply.Invoke(dock, null); Pump(80);
            Button PinRow(string id) => entries.Children.OfType<Button>().Single(b => ((DockEntry)b.Tag).Pin?.Id == id);
            DragRow(PinRow("layout-one"), PinRow("layout-two"));
            Check(Settings.Load().Pins.Select(p => p.Id).SequenceEqual(new[] { "layout-two", "layout-one" }), "physical shortcut drag in bottom-start mode updates its logical saved order");
            var windows = entries.Children.OfType<Button>().Where(b => ((DockEntry)b.Tag).Pin is null).ToArray();
            string moved = ((DockEntry)windows[^1].Tag).Key, target = ((DockEntry)windows[^2].Tag).Key;
            DragRow(windows[^1], windows[^2]);
            var keys = entries.Children.OfType<Button>().Select(b => ((DockEntry)b.Tag).Key).ToList();
            Check(keys.IndexOf(moved) < keys.IndexOf(target), "physical window drag follows reversed visual order in bottom-start mode");
            DragRow(PinRow("layout-one"), (Border)dock.FindName("WindowDropZone"));
            Check(Settings.Load().Pins.All(p => p.Id != "layout-one"), "dragging a shortcut to the normal-window zone still unpins it in bottom-start mode");
            settings.HeightMode = "pixels"; settings.FixedPanelHeight = 180; apply.Invoke(dock, null); Pump(80);
            Check(scroller.ScrollableHeight > 0 && scroller.ExtentHeight > scroller.ViewportHeight, "small fixed panels scroll the complete ordered column");
        }
        finally { dock.Close(); previous.Save(); }
    }
}
