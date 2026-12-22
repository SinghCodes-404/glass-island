namespace GlassIsland.Core;

/// <summary>Most-recent-first list of Windows folders. Windows paths ignore case, so this list does too.</summary>
public static class RecentList
{
    /// <summary>Moves <paramref name="dir"/> to the front, adding it if needed. Never leaves a duplicate behind.</summary>
    public static void Touch(List<string> list, string dir)
    {
        list.RemoveAll(d => string.Equals(d, dir, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, dir);
    }
}
