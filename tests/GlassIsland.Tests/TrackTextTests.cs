namespace GlassIsland.Tests;

public class TrackTextTests
{
    [Theory]
    [InlineData("Song (Official Video) [4K] ft. X", "Song")]
    [InlineData("Nova Lane - Glass Horizons", "Glass Horizons")]
    [InlineData("Glass Horizons - Remastered 2011", "Glass Horizons")]
    [InlineData("Glass Horizons - 2011 Remaster", "Glass Horizons")]
    [InlineData("Glass Horizons - Live at Wembley", "Glass Horizons")]
    [InlineData("Glass Horizons - Radio Edit", "Glass Horizons")]
    [InlineData("Glass Horizons - From \"The Film\"", "Glass Horizons")]
    [InlineData("Nova Lane - Glass Horizons - Official Video", "Glass Horizons")]
    [InlineData("Oasis - Live Forever", "Live Forever")]        // "Live" is part of the name here
    [InlineData("Hozier - From Eden", "From Eden")]
    [InlineData("(Untitled)", "(Untitled)")]
    public void CleanTitle(string title, string expected) => Assert.Equal(expected, TrackText.CleanTitle(title));

    [Theory]
    [InlineData("Arijit Singh - Topic", "Arijit Singh")]
    [InlineData("AdeleVEVO", "Adele")]
    public void CleanArtist(string artist, string expected) => Assert.Equal(expected, TrackText.CleanArtist(artist));

    [Theory]
    [InlineData("Simon & Garfunkel", "Simon")]
    [InlineData("Shankar, Ehsaan and Loy", "Shankar")]
    [InlineData("Maxx Andrews", "Maxx Andrews")]
    public void LeadArtist(string artist, string expected) => Assert.Equal(expected, TrackText.LeadArtist(artist));

    [Theory]
    [InlineData("AC/DC", "ac dc")]
    [InlineData("  Rock & - Roll!  ", "rock and roll")]
    [InlineData("तुम ही हो", "तुम ही हो")]                      // vowel signs must survive
    [InlineData("ਦਿਲ", "ਦਿਲ")]
    public void Norm(string text, string expected) => Assert.Equal(expected, TrackText.Norm(text));

    [Theory]
    [InlineData("Hello", "Adele", "Hello", "Adele", true)]
    [InlineData("Hello", "Adele", "Hello", "Lionel Richie", false)]
    [InlineData("Yesterday", "The Weeknd", "Yesterday", "The Beatles", false)]
    [InlineData("One", "U2", "One", "U2", true)]
    [InlineData("Tum Hi Ho", "ArijitSingh", "Tum Hi Ho", "Arijit Singh", true)]
    [InlineData("Stay", "Nova", "Stayin Alive", "Nova", false)]  // whole words only
    [InlineData("Stay", "Nova", "Stay (feat. Lane)", "Nova", true)]
    [InlineData("Hello", "", "Hello", "Adele", true)]
    [InlineData("!!!", "Nova", "Hello", "Nova", false)]
    public void IsMatch(string title, string artist, string resultTitle, string resultArtist, bool expected) =>
        Assert.Equal(expected, TrackText.IsMatch(title, artist, resultTitle, resultArtist));
}
