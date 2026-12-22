using System.Text.RegularExpressions;

namespace GlassIsland.Core;

/// <summary>
/// Cleans the titles and artists that players report, and decides whether a search result is the same song.
/// Used by the HD artwork lookup, where a wrong match would show the wrong album cover.
/// </summary>
public static partial class TrackText
{
    [GeneratedRegex(@"\(.*?\)|\[.*?\]|\s(ft\.?|feat\.?|featuring)\s.*$", RegexOptions.IgnoreCase)]
    private static partial Regex Extras();

    /// <summary>What follows the last " - " when it describes a version and is not the song's name.</summary>
    [GeneratedRegex("""
        ^(?:\d{4}\s+)?(?:
            (?:digital(?:ly)?\s+)?remaster(?:ed)?\b
          | live(?:$|\s+(?:at|from|in|on|version|session)\b)
          | (?:radio|single|album|extended|acoustic|original|mono|stereo)\s+(?:edit|version|mix)\b
          | (?:acoustic|instrumental|mono|stereo|demo|sped\s+up|slowed(?:\s.*)?|bonus\s+track)$
          | official\s+(?:music\s+|lyrics?\s+)?(?:video|audio)\b
          | from\s+["“]
        )
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex VersionNote();

    [GeneratedRegex(@"\s*-\s*Topic$|VEVO$|Official", RegexOptions.IgnoreCase)]
    private static partial Regex ArtistExtras();

    [GeneratedRegex(@"\s+(?:and|x|feat\.?|ft\.?)\s+|\s*[&,]\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ArtistSeparator();

    // \p{M} keeps combining marks: Hindi, Punjabi and many other scripts write their vowels with them.
    [GeneratedRegex(@"[^\p{L}\p{M}\p{N}]+")]
    private static partial Regex NotText();

    /// <summary>"Artist - Song (Official Video) [4K] ft. X" and "Song - Remastered 2011" both become "Song".</summary>
    public static string CleanTitle(string s)
    {
        const string dash = " - ";
        var core = Extras().Replace(s, " ").Trim();
        int last = core.LastIndexOf(dash, StringComparison.Ordinal);
        if (last > 0 && VersionNote().IsMatch(core[(last + dash.Length)..].Trim())) core = core[..last].Trim();
        int first = core.IndexOf(dash, StringComparison.Ordinal);
        if (first >= 0) core = core[(first + dash.Length)..].Trim();   // "Artist - Song" (YouTube style)
        return core.Length > 0 ? core : s.Trim();
    }

    /// <summary>"Arijit Singh - Topic" becomes "Arijit Singh".</summary>
    public static string CleanArtist(string s) => ArtistExtras().Replace(s, "").Trim();

    /// <summary>The first of several artists: "A and B", "A &amp; B" and "A, B" confuse the search.</summary>
    public static string LeadArtist(string artist) => ArtistSeparator().Split(artist)[0].Trim();

    /// <summary>Lower case, letters and digits only, single spaces.</summary>
    public static string Norm(string s) => NotText().Replace(s.ToLowerInvariant().Replace("&", " and "), " ").Trim();

    /// <summary>
    /// True when a search result is confidently the same song: the title is equal (or one extends the other by whole
    /// words), and the artists share a meaningful word. "The" and "and" don't count, or The Weeknd would match The Beatles.
    /// </summary>
    public static bool IsMatch(string title, string artist, string resultTitle, string resultArtist)
    {
        string t = Norm(title), rt = Norm(resultTitle);
        if (t.Length == 0 || rt.Length == 0) return false;
        if (rt != t && !rt.StartsWith(t + " ", StringComparison.Ordinal) && !t.StartsWith(rt + " ", StringComparison.Ordinal)) return false;

        string a = Norm(artist), ra = Norm(resultArtist);
        if (a.Length == 0) return true;
        if (ra.Length == 0) return false;
        if (a.Replace(" ", "") == ra.Replace(" ", "")) return true;    // "ArijitSinghVEVO" against "Arijit Singh"
        var theirs = ra.Split(' ').ToHashSet();
        return a.Split(' ').Any(w => w is not ("the" or "and") && w.Length >= 2 && theirs.Contains(w));
    }
}
