using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace ApexDock;

internal sealed class AddShortcutWindow : Window
{
    public Pin? Shortcut { get; private set; }
    public string[] Files { get; private set; } = Array.Empty<string>();
    public AddShortcutWindow()
    {
        Title = L.T("Добавить ярлык…"); Width = 480; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner; Appearance.StyleWindow(this);
        var panel = new StackPanel { Margin = new Thickness(24) }; Content = panel;
        panel.Children.Add(new TextBlock { Text = L.T("Путь к приложению или ссылка", "Application path or link"), Margin = new Thickness(0, 0, 0, 8) });
        var target = new TextBox { Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 8), ToolTip = "steam://rungameid/217490" }; panel.Children.Add(target);
        System.Windows.Automation.AutomationProperties.SetAutomationId(target, "ShortcutTarget");
        panel.Children.Add(new TextBlock { Text = L.T("Имя · необязательно", "Name · optional"), Margin = new Thickness(0, 8, 0, 8) });
        var name = new TextBox { Padding = new Thickness(10), MaxLength = 80, Margin = new Thickness(0, 0, 0, 16) }; panel.Children.Add(name);
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Appearance.Brush("MutedBrush") }; panel.Children.Add(error);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var browse = new Button { Content = L.T("Обзор…", "Browse…"), Padding = new Thickness(12), Margin = new Thickness(0, 0, 8, 0), Focusable = true, IsTabStop = true };
        var add = new Button { Content = L.T("Добавить", "Add"), Padding = new Thickness(12), Focusable = true, IsTabStop = true, IsDefault = true };
        System.Windows.Automation.AutomationProperties.SetAutomationId(add, "AddShortcutConfirm");
        browse.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L.T("Приложения и ярлыки|*.exe;*.lnk;*.url"), Multiselect = true, DereferenceLinks = false };
            if (dialog.ShowDialog(this) == true) { if (dialog.FileNames.Length == 1) target.Text = dialog.FileName; else { Files = dialog.FileNames; DialogResult = true; } }
        };
        add.Click += (_, _) =>
        {
            try { var pin = LaunchService.CreatePin(target.Text.Trim()); Shortcut = string.IsNullOrWhiteSpace(name.Text) ? pin : pin with { Name = name.Text.Trim() }; DialogResult = true; }
            catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException or System.Runtime.InteropServices.COMException) { error.Text = e.Message; }
        };
        actions.Children.Add(browse); actions.Children.Add(add); panel.Children.Add(actions);
    }
}
