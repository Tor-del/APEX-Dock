using System;
using System.Windows;
using System.Windows.Controls;

namespace ApexDock;

public sealed class DockColumnPanel : StackPanel
{
    private double fillHeight;
    private UIElement? stretchElement;
    public double NaturalHeight { get; private set; }
    public double FillHeight { get => fillHeight; set { if (Math.Abs(fillHeight - value) < .1) return; fillHeight = value; InvalidateMeasure(); } }
    public UIElement? StretchElement { get => stretchElement; set { if (ReferenceEquals(value, stretchElement)) return; stretchElement = value; InvalidateMeasure(); } }
    protected override Size MeasureOverride(Size available)
    {
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren) { child.Measure(new Size(available.Width, double.PositiveInfinity)); width = Math.Max(width, child.DesiredSize.Width); height += child.DesiredSize.Height; }
        NaturalHeight = height;
        return new Size(width, StretchElement is { Visibility: Visibility.Visible } ? Math.Max(height, FillHeight) : height);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        double y = 0, extra = StretchElement is { Visibility: Visibility.Visible } ? Math.Max(0, finalSize.Height - NaturalHeight) : 0;
        foreach (UIElement child in InternalChildren) { double height = child.DesiredSize.Height + (ReferenceEquals(child, StretchElement) ? extra : 0); child.Arrange(new Rect(0, y, finalSize.Width, height)); y += height; }
        return finalSize;
    }
}
