using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ApexDock;

internal static class Glyphs
{
    public static UIElement Close() => new Path { Data = Geometry.Parse("M2,2 L10,10 M10,2 L2,10"), Stroke = Appearance.Brush("MutedBrush"), StrokeThickness = 1.5, Width = 11, Height = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
}
