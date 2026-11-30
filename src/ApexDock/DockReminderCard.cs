using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;

namespace ApexDock;

internal sealed class DockReminderCard : Button
{
    private readonly Reminder reminder;
    private readonly TextBlock title = new() { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock detail = new() { FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button? pause;
    public DockReminderCard(Reminder reminder, Action changed, Action cancelled, Action open)
    {
        this.reminder = reminder; Style = (Style)FindResource("ReminderCardButton"); Margin = new Thickness(0, 4, 0, 4);
        AutomationProperties.SetAutomationId(this, "DockReminder:" + reminder.Id);
        AutomationProperties.SetName(this, reminder.Name);
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Content = grid;
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; labels.Children.Add(title); labels.Children.Add(detail); grid.Children.Add(labels);
        title.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0) }; Grid.SetColumn(actions, 1); grid.Children.Add(actions);
        actions.SetBinding(VisibilityProperty, new Binding("IsMouseOver") { Source = this, Converter = new BooleanToVisibilityConverter() });
        Button Action(string glyph, string name)
        {
            var button = new Button { Content = glyph, Width = 26, Height = 26, Style = (Style)FindResource("CloseButton") };
            AutomationProperties.SetAutomationId(button, name + reminder.Id); actions.Children.Add(button); return button;
        }
        if (reminder.Kind == "timer")
        {
            pause = Action("Ⅱ", "DockPauseReminder:");
            pause.Click += (_, e) =>
            {
                e.Handled = true;
                var now = DateTimeOffset.Now;
                if (reminder.Fired && reminder.TimerDuration is TimeSpan duration) reminder.RearmTimer(duration, now);
                else if (reminder.Paused) reminder.Resume(now);
                else reminder.Pause(now);
                changed();
            };
        }
        var cancel = Action("", "DockCancelReminder:"); cancel.Content = Glyphs.Close(); cancel.ToolTip = L.T("Отменить", "Cancel");
        AutomationProperties.SetName(cancel, (string)cancel.ToolTip);
        cancel.Click += (_, e) => { e.Handled = true; cancelled(); };
        Click += (_, e) => { if (ReferenceEquals(e.Source, this)) { e.Handled = true; open(); } };
        Update(DateTimeOffset.Now);
    }
    public void Update(DateTimeOffset now)
    {
        AutomationProperties.SetName(this, reminder.Name);
        title.Text = reminder.Name + (reminder.Kind == "alarm" ? " · " + reminder.Due.LocalDateTime.ToString("HH:mm", L.Culture) : "");
        detail.Text = reminder.Kind == "alarm" && !reminder.Fired ? reminder.Countdown(now) : reminder.Status(now);
        ToolTip = reminder.Name + "\n" + reminder.Status(now) + (reminder.Kind == "alarm" ? "\n" + reminder.RepeatDescription : "");
        if (pause is not null)
        {
            pause.Content = reminder.Fired ? "↻" : reminder.Paused ? "▶" : "Ⅱ";
            pause.ToolTip = reminder.Fired ? L.T("Перезапустить таймер", "Restart timer") : reminder.Paused ? L.T("Продолжить", "Resume") : L.T("Пауза", "Pause");
            AutomationProperties.SetName(pause, (string)pause.ToolTip);
            pause.IsEnabled = reminder.Fired ? reminder.TimerDuration is TimeSpan duration && duration > TimeSpan.Zero && duration <= TimeSpan.FromDays(365) : reminder.Paused || reminder.Due > now;
        }
    }
}
