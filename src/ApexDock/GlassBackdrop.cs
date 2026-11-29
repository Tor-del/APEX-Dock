using System;
using System.Runtime.InteropServices;

namespace ApexDock;

internal static class GlassBackdrop
{
    // AccentPolicy is an undocumented compositor API: keep an explicit opaque fallback.
    public static bool Apply(nint hwnd, bool enabled)
    {
        var tint = Appearance.Surface;
        var policy = new Native.AccentPolicy { State = enabled ? 4 : 0, Flags = 2, GradientColor = 0x99000000u | (uint)(tint.B << 16 | tint.G << 8 | tint.R) };
        nint buffer = Marshal.AllocHGlobal(Marshal.SizeOf<Native.AccentPolicy>());
        try
        {
            Marshal.StructureToPtr(policy, buffer, false);
            var data = new Native.CompositionAttributeData { Attribute = 19, Data = buffer, Size = (nuint)Marshal.SizeOf<Native.AccentPolicy>() };
            return Native.SetWindowCompositionAttribute(hwnd, ref data);
        }
        catch (EntryPointNotFoundException) { return false; }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
