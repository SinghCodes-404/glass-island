using System.IO;
using System.Text.Json;

namespace GlassIsland.Core;

public sealed class TodoDto
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

public sealed partial class AppSettings
{
    public List<string> Favorites { get; set; } = [];
    public List<TodoDto> Todos { get; set; } = [];

    /// <summary>"Manual" or "Auto" (light between LightHour and DarkHour).</summary>
    public string ThemeMode { get; set; } = "Manual";
    public int LightHour { get; set; } = 7;
    public int DarkHour { get; set; } = 19;

    public bool MatchAccentToWallpaper { get; set; }
    /// <summary>When a player only provides tiny artwork (Firefox: 60 px), look up 600 px art on iTunes.</summary>
    public bool OnlineArtwork { get; set; } = true;
    /// <summary>Gemini model for the assistant (the API key itself is stored separately, encrypted).</summary>
    public string AssistantModel { get; set; } = "gemini-3.8-flash";
    public bool LiquidGlass { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    /// <summary>Seconds of no interaction before the pill tucks into a line; 0 = never.</summary>
    public int TuckSeconds { get; set; } = 4;
    /// <summary>"Line" (slim indicator) or "Hidden" (nothing; hover the top edge to reveal).</summary>
    public string TuckStyle { get; set; } = "Line";
    /// <summary>Monitor the island sits on, such as "\\.\DISPLAY2"; "" = the main display.</summary>
    public string IslandDisplay { get; set; } = "";
    public int FocusMinutes { get; set; } = 25;
    public int RotateMinutes { get; set; }
    /// <summary>-1 = all monitors, otherwise the Wallpaper Engine monitor index.</summary>
    public int Monitor { get; set; } = -1;

    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlassIsland");
    static readonly string FilePath = Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DataDir => Dir;

    public static AppSettings Load() => LoadFrom(FilePath);

    /// <summary>
    /// Reads the settings, or starts fresh when there are none. An unreadable file is first copied to
    /// "settings.json.bad": it also holds the task list, and the next save would otherwise replace it for good.
    /// </summary>
    public static AppSettings LoadFrom(string path)
    {
        try
        {
            if (File.Exists(path))
                return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings()).Sanitize();
        }
        catch
        {
            try { File.Copy(path, path + ".bad", overwrite: true); } catch { /* best effort */ }
        }
        return new AppSettings();
    }

    /// <summary>Writes to a temporary file, then swaps it in, so a crash mid-write can't leave half a file.</summary>
    public void SaveTo(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Repairs values that a hand-edited or damaged file can contain and the app can't work with.</summary>
    public AppSettings Sanitize()
    {
        Favorites = Favorites?.Where(f => !string.IsNullOrEmpty(f)).Distinct().ToList() ?? [];
        Todos = Todos?.Where(t => !string.IsNullOrWhiteSpace(t?.Text)).ToList() ?? [];
        if (ThemeMode is not ("Manual" or "Auto")) ThemeMode = "Manual";
        if (TuckStyle is not ("Line" or "Hidden")) TuckStyle = "Line";
        IslandDisplay ??= "";
        if (string.IsNullOrWhiteSpace(AssistantModel)) AssistantModel = new AppSettings().AssistantModel;
        LightHour = Math.Clamp(LightHour, 0, 23);
        DarkHour = Math.Clamp(DarkHour, 0, 23);
        if (FocusMinutes is < 1 or > 240) FocusMinutes = 25;
        if (TuckSeconds is < 0 or > 3600) TuckSeconds = 4;
        if (RotateMinutes is < 0 or > 1440) RotateMinutes = 0;
        if (Monitor < -1) Monitor = -1;
        return this;
    }
}
