namespace GlassIsland.Core;

/// <summary>A connected monitor. Windows names them "\\.\DISPLAY1", "\\.\DISPLAY2" and so on.</summary>
public readonly record struct Display(string Name, bool IsPrimary);

/// <summary>
/// Which monitor the island sits on. The setting is a display name, or "" for the main display. A chosen monitor
/// that is unplugged falls back to the main one, and is used again when it comes back.
/// </summary>
public static class DisplayChoice
{
    /// <summary>Position in the list of the monitor to use, or -1 when the list is empty.</summary>
    public static int Find(IReadOnlyList<Display> displays, string saved)
    {
        int primary = displays.Count > 0 ? 0 : -1;
        for (int i = 0; i < displays.Count; i++)
        {
            if (saved.Length > 0 && string.Equals(displays[i].Name, saved, StringComparison.OrdinalIgnoreCase)) return i;
            if (displays[i].IsPrimary) primary = i;
        }
        return primary;
    }

    /// <summary>The setting for the next monitor: the main one first, then the others in order, then the main one again.</summary>
    public static string Next(IReadOnlyList<Display> displays, string saved)
    {
        int current = Find(displays, saved);
        if (current < 0) return "";
        var others = displays.Where(d => !d.IsPrimary).Select(d => d.Name).ToList();
        int next = displays[current].IsPrimary ? 0 : others.IndexOf(displays[current].Name) + 1;
        return next < others.Count ? others[next] : "";
    }

    public static string Label(IReadOnlyList<Display> displays, string saved)
    {
        int current = Find(displays, saved);
        if (current < 0 || displays[current].IsPrimary) return "Main display";
        var number = new string(displays[current].Name.Where(char.IsAsciiDigit).ToArray());
        return number.Length > 0 ? "Display " + number : "Other display";
    }
}
