using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace ApexDock;

internal sealed class NoticeWindow : Window
{
    public NoticeWindow(string title, string message, bool confirm = false)
    {
        Title = title; Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 22), FontSize = 14 });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; panel.Children.Add(actions);
        if (confirm) { var cancel = new Button { Content = L.T("Отмена", "Cancel"), IsCancel = true, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 8, 0), Focusable = true, IsTabStop = true }; cancel.Click += (_, _) => DialogResult = false; actions.Children.Add(cancel); }
        var ok = new Button { Content = confirm ? L.T("Сбросить и перезапустить", "Reset and restart") : L.T("ОК", "OK"), IsDefault = true, IsCancel = !confirm, Padding = new Thickness(14, 10, 14, 10), Focusable = true, IsTabStop = true };
        AutomationProperties.SetAutomationId(ok, confirm ? "ConfirmResetSettings" : "DismissNotice");
        ok.Click += (_, _) => DialogResult = true; actions.Children.Add(ok);
    }
}
