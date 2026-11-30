using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace ApexDock;

internal static class Appearance
{
    public static bool Dark { get; private set; } = true;
    public static Color Accent { get; private set; } = Color.FromRgb(126, 208, 255);
    public static Color Surface => Dark ? Color.FromRgb(24, 33, 47) : Color.FromRgb(239, 244, 250);
    public static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
    public static bool TryColor(string text, out Color color)
    {
        color = default;
        if (text.Length != 7 || text[0] != '#') return false;
        try { color = (Color)ColorConverter.ConvertFromString(text); return true; } catch (FormatException) { return false; }
    }
    public static void Apply(Settings settings)
    {
        bool light = false;
        try { using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); light = key?.GetValue("AppsUseLightTheme") is int n && n != 0; } catch (System.Security.SecurityException) { }
        Dark = settings.Theme == "dark" || settings.Theme != "light" && !light;
        Accent = settings.UseSystemAccent ? SystemParameters.WindowGlassColor : TryColor(settings.AccentColor, out var c) ? c : Color.FromRgb(126, 208, 255);
        Accent = Color.FromRgb(Accent.R, Accent.G, Accent.B);
        var resources = Application.Current.Resources;
        void Set(string name, Color value) => resources[name] = new SolidColorBrush(value);
        Set("TextBrush", Dark ? Color.FromRgb(245, 249, 255) : Color.FromRgb(25, 35, 49));
        Set("MutedBrush", Dark ? Color.FromRgb(179, 196, 216) : Color.FromRgb(71, 88, 108));
        Set("SurfaceBrush", Surface);
        Set("CardBrush", Dark ? Color.FromRgb(33, 45, 61) : Color.FromRgb(225, 233, 243));
        Set("MenuBrush", Surface with { A = 248 });
        Set("HoverBrush", Accent with { A = 48 });
        Set("BorderBrush", Dark ? Color.FromArgb(45, 200, 220, 240) : Color.FromArgb(60, 40, 60, 80));
        Set("TrackBrush", Dark ? Color.FromRgb(82, 97, 118) : Color.FromRgb(159, 174, 193));
        Set("AccentBrush", Accent);
        double Channel(byte value) { double component = value / 255.0; return component <= .04045 ? component / 12.92 : Math.Pow((component + .055) / 1.055, 2.4); }
        double luminance = .2126 * Channel(Accent.R) + .7152 * Channel(Accent.G) + .0722 * Channel(Accent.B);
        Set("AccentTextBrush", luminance > .179 ? Colors.Black : Colors.White);
    }
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
    public static void StyleWindow(Window window)
    {
        window.SetResourceReference(Control.BackgroundProperty, "SurfaceBrush");
        window.SetResourceReference(Control.ForegroundProperty, "TextBrush");
        void TitleBar() { int value = Dark ? 1 : 0; DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 20, ref value, 4); }
        if (new System.Windows.Interop.WindowInteropHelper(window).Handle != 0) TitleBar();
        else window.SourceInitialized += (_, _) => TitleBar();
    }
}
