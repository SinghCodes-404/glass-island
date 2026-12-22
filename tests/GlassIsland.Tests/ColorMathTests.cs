namespace GlassIsland.Tests;

public class ColorMathTests
{
    static byte[] Image(params (byte R, byte G, byte B, int Count)[] parts) =>
        parts.SelectMany(p => Enumerable.Repeat(new byte[] { p.B, p.G, p.R, 255 }, p.Count)).SelectMany(x => x).ToArray();

    [Fact]
    public void Hsv_round_trip_returns_the_same_colour()
    {
        for (int r = 0; r < 256; r += 15)
            for (int g = 0; g < 256; g += 15)
                for (int b = 0; b < 256; b += 15)
                {
                    var (h, s, v) = ColorMath.ToHsv(r / 255.0, g / 255.0, b / 255.0);
                    Assert.Equal(((byte)r, (byte)g, (byte)b), ColorMath.FromHsv(h, s, v));
                }
    }

    [Theory]
    [InlineData(255, 0, 0, 0)]
    [InlineData(0, 255, 0, 120)]
    [InlineData(0, 0, 255, 240)]
    [InlineData(255, 0, 255, 300)]
    public void Hue_of_pure_colours(double r, double g, double b, double hue) =>
        Assert.Equal(hue, ColorMath.ToHsv(r / 255, g / 255, b / 255).H, 6);

    [Fact]
    public void A_small_vivid_area_beats_a_large_grey_one() =>
        Assert.Equal(((byte)255, (byte)0, (byte)0), ColorMath.Dominant(Image((128, 128, 128, 900), (255, 0, 0, 100)))!.Value);

    [Fact]
    public void A_grey_image_gives_its_average() =>
        Assert.Equal(((byte)100, (byte)100, (byte)100), ColorMath.Dominant(Image((50, 50, 50, 10), (150, 150, 150, 10)))!.Value);

    [Fact]
    public void An_empty_image_gives_nothing() => Assert.Null(ColorMath.Dominant([]));

    [Fact]
    public void Normalize_lifts_dark_colours_and_keeps_grey_grey()
    {
        var (r, g, b) = ColorMath.Normalize(40, 0, 0);
        Assert.InRange(ColorMath.ToHsv(r / 255.0, g / 255.0, b / 255.0).V, 0.61, 0.96);
        var grey = ColorMath.Normalize(10, 10, 10);
        Assert.True(grey.R == grey.G && grey.G == grey.B);
    }
}
