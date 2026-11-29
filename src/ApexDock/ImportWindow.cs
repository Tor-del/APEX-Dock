using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ApexDock;

internal sealed class ImportWindow : Window
{
    public IReadOnlyList<TaskbarShortcut> Selected { get; private set; } = Array.Empty<TaskbarShortcut>();
    public ImportWindow(IReadOnlyList<TaskbarShortcut> candidates)
    {
        Title = L.T("Импорт с панели задач"); Width = 430; Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        Appearance.StyleWindow(this);
        var grid = new Grid { Margin = new Thickness(20) }; Content = grid;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition()); grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var note = new TextBlock { Text = candidates.Count == 0 ? L.T("Доступных ярлыков панели задач не найдено.") : L.T("Выберите ярлыки для копирования в dock. Исходные закрепления Windows сохранятся.\nПриложения без LNK-ярлыка могут отсутствовать в списке."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 16) };
        grid.Children.Add(note);
        var panel = new StackPanel();
        foreach (var candidate in candidates) panel.Children.Add(new CheckBox { Content = candidate.Name, Tag = candidate, IsChecked = true, Margin = new Thickness(0, 6, 0, 8) });
        var scroll = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }; Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        var cancel = new Button { Content = L.T("Отмена"), IsCancel = true, Padding = new Thickness(16, 9, 16, 9), Focusable = true };
        var import = new Button { Content = L.T("Импортировать"), IsDefault = true, IsEnabled = candidates.Count > 0, Padding = new Thickness(16, 9, 16, 9), Margin = new Thickness(8, 0, 0, 0), Background = Appearance.Brush("HoverBrush"), Focusable = true };
        cancel.Click += (_, _) => Close();
        import.Click += (_, _) => { Selected = panel.Children.OfType<CheckBox>().Where(box => box.IsChecked == true).Select(box => (TaskbarShortcut)box.Tag).ToList(); DialogResult = true; };
        actions.Children.Add(cancel); actions.Children.Add(import); Grid.SetRow(actions, 2); grid.Children.Add(actions);
    }
}
