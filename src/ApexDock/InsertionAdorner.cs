using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace ApexDock;

internal sealed class InsertionAdorner : Adorner
{
    public double Position { get; }
    private readonly Rect viewport;
    public InsertionAdorner(UIElement element, double position, Rect viewport) : base(element)
    { Position = position; this.viewport = viewport; IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext context)
    {
        var brush = Appearance.Brush("AccentBrush");
        context.PushClip(new RectangleGeometry(viewport));
        context.DrawLine(new Pen(brush, 2), new Point(5, Position), new Point(AdornedElement.RenderSize.Width - 5, Position));
        context.Pop();
    }
}
