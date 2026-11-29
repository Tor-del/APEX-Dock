using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ApexDock;

internal sealed class DragPreviewWindow : Window
{
    private readonly double offsetX, offsetY;
    private int lastX = int.MinValue, lastY = int.MinValue, lastWidth, lastHeight;
    public DragPreviewWindow(FrameworkElement source, Window owner, Point offset)
    {
        Owner = owner; Title = "APEX Dock drag preview"; Width = source.ActualWidth + 16; Height = source.ActualHeight + 16;
        offsetX = offset.X + 8; offsetY = offset.Y + 8;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize;
        ShowActivated = false; ShowInTaskbar = false; Topmost = true; IsHitTestVisible = false; IsEnabled = false;
        double scale = VisualTreeHelper.GetDpi(source).DpiScaleX;
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(source.ActualWidth * scale)), Math.Max(1, (int)Math.Ceiling(source.ActualHeight * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(source); bitmap.Freeze();
        Content = new Border { Margin = new Thickness(8), Background = new SolidColorBrush(Appearance.Surface with { A = 230 }), CornerRadius = new CornerRadius(16), Child = new Image { Source = bitmap, Stretch = Stretch.Fill }, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Opacity = .35 } };
        SourceInitialized += (_, _) =>
        {
            nint handle = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(handle, -20, (nint)(Native.GetWindowLong(handle, -20).ToInt64() | 0x08000020L | 0x80L));
            HwndSource.FromHwnd(handle).CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
        };
        Loaded += (_, _) => UpdatePosition();
    }
    public void UpdatePosition()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0 || !Native.GetCursorPos(out var point)) return;
        double scale = Math.Max(1, Native.GetDpiForWindow(handle) / 96.0);
        int x = (int)Math.Round(point.X - offsetX * scale), y = (int)Math.Round(point.Y - offsetY * scale), width = (int)Math.Round(Width * scale), height = (int)Math.Round(Height * scale);
        if (x == lastX && y == lastY && width == lastWidth && height == lastHeight) return;
        lastX = x; lastY = y; lastWidth = width; lastHeight = height;
        Native.SetWindowPos(handle, -1, x, y, width, height, 0x10 | 0x40);
    }
}
