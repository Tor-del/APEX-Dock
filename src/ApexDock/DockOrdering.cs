using System.Collections.Generic;

namespace ApexDock;

internal static class DockOrdering
{
    public static bool Move<T>(List<T> items, T source, T target, bool after)
    {
        int from = items.IndexOf(source), to = items.IndexOf(target);
        if (from < 0 || to < 0 || from == to) return false;
        items.RemoveAt(from);
        to = items.IndexOf(target);
        items.Insert(to + (after ? 1 : 0), source);
        return true;
    }
}
