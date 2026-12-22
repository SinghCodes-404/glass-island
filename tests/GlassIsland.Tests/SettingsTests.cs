namespace GlassIsland.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("glass-island-tests").FullName;
    string FilePath => Path.Combine(_dir, "sub", "settings.json");
    public void Dispose() => Directory.Delete(_dir, true);

    AppSettings LoadText(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, json);
        return AppSettings.LoadFrom(FilePath);
    }

    [Fact]
    public void A_missing_file_gives_the_defaults()
    {
        var s = AppSettings.LoadFrom(FilePath);
        Assert.Equal(25, s.FocusMinutes);
        Assert.Equal(-1, s.Monitor);
        Assert.Empty(s.Todos);
    }

    [Fact]
    public void Saved_settings_come_back()
    {
        new AppSettings { FocusMinutes = 50, TuckStyle = "Hidden", Favorites = ["a"], Todos = [new() { Text = "ਪੜ੍ਹਾਈ", Done = true }] }.SaveTo(FilePath);
        var s = AppSettings.LoadFrom(FilePath);
        Assert.Equal(50, s.FocusMinutes);
        Assert.Equal("Hidden", s.TuckStyle);
        Assert.Equal(["a"], s.Favorites);
        Assert.Equal("ਪੜ੍ਹਾਈ", Assert.Single(s.Todos).Text);
        Assert.True(s.Todos[0].Done);
    }

    [Fact]
    public void Saving_replaces_the_old_file_and_leaves_no_temporary_one()
    {
        new AppSettings { FocusMinutes = 15 }.SaveTo(FilePath);
        new AppSettings { FocusMinutes = 50 }.SaveTo(FilePath);
        Assert.Equal(50, AppSettings.LoadFrom(FilePath).FocusMinutes);
        Assert.Single(Directory.GetFiles(Path.GetDirectoryName(FilePath)!));
    }

    [Fact]
    public void A_damaged_file_is_kept_aside()
    {
        const string damaged = "{ \"Todos\": [ { \"Text\": \"finish assignment\"";
        Assert.Empty(LoadText(damaged).Todos);
        Assert.Equal(damaged, File.ReadAllText(FilePath + ".bad"));
    }

    [Fact]
    public void Null_lists_and_entries_are_repaired()
    {
        var s = LoadText("""{ "Favorites": null, "Todos": [ null, { "Text": null }, { "Text": "real" } ] }""");
        Assert.Empty(s.Favorites);
        Assert.Equal("real", Assert.Single(s.Todos).Text);
    }

    [Fact]
    public void Impossible_values_are_repaired()
    {
        var s = LoadText("""{ "FocusMinutes": 0, "TuckSeconds": -5, "RotateMinutes": 99999999, "Monitor": -9, "LightHour": 40, "ThemeMode": "x", "TuckStyle": null, "IslandDisplay": null, "AssistantModel": "" }""");
        Assert.Equal((25, 4, 0, -1, 23), (s.FocusMinutes, s.TuckSeconds, s.RotateMinutes, s.Monitor, s.LightHour));
        Assert.Equal(("Manual", "Line", ""), (s.ThemeMode, s.TuckStyle, s.IslandDisplay));
        Assert.NotEmpty(s.AssistantModel);
    }

    [Theory]
    [InlineData(0)]    // never tuck
    [InlineData(15)]
    public void Valid_tuck_delays_are_kept(int seconds) => Assert.Equal(seconds, LoadText($$"""{ "TuckSeconds": {{seconds}} }""").TuckSeconds);
}
