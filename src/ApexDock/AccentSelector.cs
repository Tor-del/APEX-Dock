using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexDock;

internal sealed class AccentSelector : StackPanel
{
    public AccentSelector(string initial, Action<string> changed)
    {
        Margin = new Thickness(0, 0, 0, 18);
        Color selected = Appearance.TryColor(initial, out var color) ? color : Color.FromRgb(126, 208, 255);
        var swatch = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 10, 0), Background = new SolidColorBrush(selected) };
        var label = new TextBlock { Text = Hex(selected), VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { Orientation = Orientation.Horizontal }; content.Children.Add(swatch);
        content.Children.Add(new TextBlock { Text = L.T("Выбрать цвет…", "Choose color…"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }); content.Children.Add(label);
        var choose = new Button { Content = content, Padding = new Thickness(12, 9, 12, 9), HorizontalAlignment = HorizontalAlignment.Left, Focusable = true, IsTabStop = true, ToolTip = L.T("Выбрать цвет…", "Choose color…") };
        AutomationProperties.SetAutomationId(choose, "ChooseAccentColor"); AutomationProperties.SetName(choose, (string)choose.ToolTip); Children.Add(choose);
        choose.Click += (_, _) =>
        {
            var dialog = new AccentColorDialog(selected, preview => { selected = preview; swatch.Background = new SolidColorBrush(preview); label.Text = Hex(preview); changed(Hex(preview)); }) { Owner = Window.GetWindow(this) };
            dialog.ShowDialog();
        };
    }
    private static string Hex(Color value) => $"#{value.R:X2}{value.G:X2}{value.B:X2}";
}
