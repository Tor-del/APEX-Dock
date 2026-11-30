namespace ApexDock;

internal static class UpdateFeatures
{
    // Disable for distribution channels that manage their own application updates.
    public static bool DirectUpdatesEnabled =>
#if APEX_DIRECT_UPDATES
        true;
#else
        false;
#endif
}
