namespace GlassIsland.Core;

/// <summary>The colour arithmetic behind <see cref="ColorTools"/>, on plain numbers so it can be tested without WPF.</summary>
public static class ColorMath
{
    /// <summary>
    /// Most prominent vivid colour of a BGRA image: a 36-bin hue histogram weighted by saturation² × brightness.
    /// Falls back to the average colour for images that are mostly grey. Null for an empty image.
    /// </summary>
    public static (byte R, byte G, byte B)? Dominant(ReadOnlySpan<byte> bgra)
    {
        if (bgra.Length < 4) return null;
        const int bins = 36;
        var weight = new double[bins];
        var sr = new double[bins]; var sg = new double[bins]; var sb = new double[bins];
        double tr = 0, tg = 0, tb = 0; int total = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            double b = bgra[i] / 255.0, g = bgra[i + 1] / 255.0, r = bgra[i + 2] / 255.0;
            tr += r; tg += g; tb += b; total++;
            var (hue, s, v) = ToHsv(r, g, b);
            if (s < 0.18 || v < 0.18) continue;
            double wgt = s * s * v; // favour vivid, bright pixels
            int bin = (int)(hue / 360.0 * bins) % bins;
            weight[bin] += wgt; sr[bin] += r * wgt; sg[bin] += g * wgt; sb[bin] += b * wgt;
        }

        // Neighbouring bins count half, so a hue that straddles a bin edge isn't split into two weak ones.
        double Score(int i) => weight[i] + 0.5 * (weight[(i + 1) % bins] + weight[(i + bins - 1) % bins]);
        int best = 0;
        for (int i = 1; i < bins; i++)
            if (Score(i) > Score(best)) best = i;

        double w = weight[best];
        return w > 0.5
            ? (Byte(sr[best] / w), Byte(sg[best] / w), Byte(sb[best] / w))
            : (Byte(tr / total), Byte(tg / total), Byte(tb / total));
    }

    /// <summary>Clamps saturation/brightness into a range that reads well as a UI accent. Greys stay grey.</summary>
    public static (byte R, byte G, byte B) Normalize(byte r, byte g, byte b)
    {
        var (h, s, v) = ToHsv(r / 255.0, g / 255.0, b / 255.0);
        s = s < 0.12 ? s : Math.Clamp(s, 0.45, 0.85);
        v = Math.Clamp(v, 0.62, 0.95);
        return FromHsv(h, s, v);
    }

    /// <summary>RGB in 0..1 to hue 0..360, saturation 0..1, value 0..1.</summary>
    public static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h;
        if (d == 0) h = 0;
        else if (max == r) h = 60 * (((g - b) / d) % 6);
        else if (max == g) h = 60 * ((b - r) / d + 2);
        else h = 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    public static (byte R, byte G, byte B) FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x)
        };
        return (Byte(r + m), Byte(g + m), Byte(b + m));
    }

    static byte Byte(double unit) => (byte)Math.Round(Math.Clamp(unit, 0, 1) * 255);
}
