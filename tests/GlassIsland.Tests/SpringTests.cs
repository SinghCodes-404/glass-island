namespace GlassIsland.Tests;

public class SpringTests
{
    static double After(double seconds, int fps, double damping = 26)
    {
        var s = new Spring(0, 300, damping) { Target = 100 };
        for (int i = 0; i < seconds * fps; i++) s.Step(1.0 / fps);
        return s.Value;
    }

    [Fact]
    public void Reaches_the_target_and_stops()
    {
        var s = new Spring(0) { Target = 100 };
        int frames = 0;
        while (s.Step(1 / 60.0)) Assert.True(++frames < 300, "still moving after five seconds");
        Assert.True(s.IsSettled);
        Assert.Equal(100, s.Value);
        Assert.False(s.Step(1 / 60.0));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void Moves_the_same_way_at_different_refresh_rates(int fps) => Assert.Equal(After(0.1, 240), After(0.1, fps), 6);

    /// <summary>144 Hz doesn't divide evenly into the 240 Hz sub-steps, so a small difference is expected.</summary>
    [Fact]
    public void Stays_close_at_144_Hz() => Assert.InRange(After(0.25, 144), After(0.25, 240) - 2, After(0.25, 240) + 2);

    [Fact]
    public void Low_damping_overshoots_and_high_damping_does_not()
    {
        double Peak(double damping)
        {
            var s = new Spring(0, 300, damping) { Target = 100 };
            double peak = 0;
            while (s.Step(1 / 60.0)) peak = Math.Max(peak, s.Value);
            return peak;
        }
        Assert.True(Peak(15) > 105);
        Assert.True(Peak(40) < 100.5);
    }

    [Fact]
    public void Snap_jumps_to_the_target()
    {
        var s = new Spring(0) { Target = 7 };
        s.Step(0.01);
        s.Snap();
        Assert.True(s.IsSettled);
        Assert.Equal(7, s.Value);
    }
}
