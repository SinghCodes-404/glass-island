namespace GlassIsland.Tests;

public class DisplayChoiceTests
{
    // The main display is not always the first one Windows lists.
    static readonly Display[] Three = [new(@"\\.\DISPLAY1", false), new(@"\\.\DISPLAY2", true), new(@"\\.\DISPLAY3", false)];

    [Theory]
    [InlineData("", 1)]
    [InlineData(@"\\.\DISPLAY3", 2)]
    [InlineData(@"\\.\display1", 0)]
    [InlineData(@"\\.\DISPLAY9", 1)]   // unplugged: back to the main display
    public void Finds_the_saved_display_or_the_main_one(string saved, int expected) =>
        Assert.Equal(expected, DisplayChoice.Find(Three, saved));

    [Fact]
    public void Next_visits_every_display_and_returns_to_the_main_one()
    {
        var first = DisplayChoice.Next(Three, "");
        var second = DisplayChoice.Next(Three, first);
        Assert.Equal((@"\\.\DISPLAY1", @"\\.\DISPLAY3", ""), (first, second, DisplayChoice.Next(Three, second)));
    }

    [Fact]
    public void Next_moves_on_from_an_unplugged_display() =>
        Assert.Equal(@"\\.\DISPLAY1", DisplayChoice.Next(Three, @"\\.\DISPLAY9"));

    [Fact]
    public void A_single_or_missing_display_means_the_main_one()
    {
        Assert.Equal("", DisplayChoice.Next([Three[1]], ""));
        Assert.Equal("", DisplayChoice.Next([], @"\\.\DISPLAY3"));
        Assert.Equal(-1, DisplayChoice.Find([], ""));
    }

    [Theory]
    [InlineData("", "Main display")]
    [InlineData(@"\\.\DISPLAY3", "Display 3")]
    [InlineData(@"\\.\DISPLAY9", "Main display")]
    public void Labels(string saved, string expected) => Assert.Equal(expected, DisplayChoice.Label(Three, saved));
}
