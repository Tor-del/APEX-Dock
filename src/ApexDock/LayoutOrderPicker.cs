using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ApexDock;

internal sealed class LayoutOrderPicker : StackPanel
{
    public LayoutOrderPicker(Settings settings, Action changed)
    {
        Margin = new Thickness(0, 0, 0, 20);
        string token = Guid.NewGuid().ToString("N"); string? dragging = null; DragPreviewWindow? preview = null;
        const string format = "ApexDock.LayoutOrder";
        bool OwnDrag(DragEventArgs e) => dragging is not null && e.Data.GetData(format) as string == token + "|" + dragging;
        void Draw()
        {
            Children.Clear(); var order = DockLayout.Order(settings.SectionOrder, settings.FlexibleSpacer);
            for (int i = 0; i < order.Count; i++)
            {
                int position = i; string key = order[i];
                var card = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 9, 9, 9), Margin = new Thickness(0, 0, 0, 8), AllowDrop = true, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Cursor = Cursors.SizeAll };
                card.SetResourceReference(Border.BackgroundProperty, "CardBrush");
                AutomationProperties.SetAutomationId(card, "LayoutSection:" + key);
                var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); card.Child = grid;
                grid.Children.Add(new TextBlock { Text = $"{i + 1}.  " + DockLayout.Name(key), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
                var actions = new StackPanel { Orientation = Orientation.Horizontal }; Grid.SetColumn(actions, 1); grid.Children.Add(actions);
                void Move(int offset) { (order[position], order[position + offset]) = (order[position + offset], order[position]); settings.SectionOrder = order; Draw(); changed(); }
                foreach (int delta in new[] { -1, 1 })
                {
                    var button = new Button { Content = delta < 0 ? "↑" : "↓", Width = 30, Height = 30, Margin = new Thickness(3, 0, 0, 0), IsEnabled = position + delta >= 0 && position + delta < order.Count, Focusable = true, IsTabStop = true };
                    button.ToolTip = delta < 0 ? L.T("Выше в списке", "Move up") : L.T("Ниже в списке", "Move down");
                    AutomationProperties.SetName(button, (string)button.ToolTip + ": " + DockLayout.Name(key));
                    AutomationProperties.SetAutomationId(button, (delta < 0 ? "MoveSectionUp:" : "MoveSectionDown:") + key);
                    button.Click += (_, _) => Move(delta); actions.Children.Add(button);
                }
                Children.Add(card);
                Point press = default; bool armed = false;
                card.PreviewMouseLeftButtonDown += (_, e) =>
                {
                    DependencyObject? node = e.OriginalSource as DependencyObject;
                    while (node is not null && !ReferenceEquals(node, card)) { if (node is Button) return; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node); }
                    press = e.GetPosition(card); armed = card.CaptureMouse();
                };
                card.PreviewMouseLeftButtonUp += (_, _) => { armed = false; card.ReleaseMouseCapture(); };
                card.PreviewMouseMove += (_, e) =>
                {
                    if (!armed || dragging is not null || e.LeftButton != MouseButtonState.Pressed) return;
                    var point = e.GetPosition(card); if (Math.Abs(point.X - press.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y - press.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    armed = false; dragging = key; card.ReleaseMouseCapture();
                    preview = new DragPreviewWindow(card, Window.GetWindow(this), press); preview.Show(); card.Opacity = .45;
                    try { DragDrop.DoDragDrop(card, new DataObject(format, token + "|" + key), DragDropEffects.Move); }
                    finally { preview.Close(); preview = null; card.Opacity = 1; dragging = null; Draw(); }
                };
                card.GiveFeedback += (_, _) => preview?.UpdatePosition();
                card.DragOver += (_, e) =>
                {
                    if (!OwnDrag(e)) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
                    e.Effects = DragDropEffects.Move; e.Handled = true;
                    card.BorderBrush = Appearance.Brush("AccentBrush"); card.BorderThickness = new Thickness(0, e.GetPosition(card).Y < card.ActualHeight / 2 ? 2 : 0, 0, e.GetPosition(card).Y >= card.ActualHeight / 2 ? 2 : 0);
                };
                card.DragLeave += (_, _) => { card.BorderBrush = Brushes.Transparent; card.BorderThickness = new Thickness(1); };
                card.Drop += (_, e) =>
                {
                    if (!OwnDrag(e)) return;
                    e.Handled = true; e.Effects = DragDropEffects.Move;
                    if (dragging == key) return;
                    bool after = e.GetPosition(card).Y >= card.ActualHeight / 2;
                    order.Remove(dragging!); int destination = order.IndexOf(key) + (after ? 1 : 0); order.Insert(destination, dragging!);
                    settings.SectionOrder = order; changed();
                };
            }
        }
        Draw();
    }
}
