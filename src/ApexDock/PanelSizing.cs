using System;

namespace ApexDock;

internal static class PanelSizing
{
    public static double Height(Settings settings, double naturalDips, int screenPixels, double scale)
    {
        double maximum = Math.Max(1, screenPixels / scale);
        if (settings.HeightMode == "percent") return Math.Clamp(screenPixels * Math.Clamp(settings.PanelHeightPercent, 1, 100) / 100 / scale, Math.Min(180 / scale, maximum), maximum);
        if (settings.HeightMode == "pixels") return Math.Clamp(settings.FixedPanelHeight / scale, Math.Min(180 / scale, maximum), maximum);
        return Math.Clamp(naturalDips, Math.Min(210, maximum), maximum);
    }
}
