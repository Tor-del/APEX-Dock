using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace ApexDock;

internal static class TrayGlyph
{
    public static bool LightTaskbar()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }
    public static Icon Create(bool light)
    {
        using var bitmap = new Bitmap(32, 32); using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias; graphics.Clear(Color.Transparent);
        using var pen = new Pen(light ? Color.FromArgb(32, 39, 50) : Color.White, 2.2f);
        using var brush = new SolidBrush(pen.Color);
        using var outline = Rounded(4, 1.5f, 24, 29, 5); graphics.DrawPath(pen, outline);
        for (int i = 0; i < 3; i++) { using var slot = Rounded(10, 7 + i * 7, 12, 4, 1.6f); graphics.FillPath(brush, slot); }
        nint handle = bitmap.GetHicon();
        try { using var borrowed = Icon.FromHandle(handle); return (Icon)borrowed.Clone(); } finally { Native.DestroyIcon(handle); }
    }
    private static GraphicsPath Rounded(float x, float y, float w, float h, float radius)
    {
        var path = new GraphicsPath(); float d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90); path.AddArc(x + w - d, y, d, d, 270, 90); path.AddArc(x + w - d, y + h - d, d, d, 0, 90); path.AddArc(x, y + h - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
}
