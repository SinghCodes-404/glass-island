using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassIsland.Core;

/// <summary>Colour helpers on WPF types. The arithmetic itself lives in <see cref="ColorMath"/>.</summary>
public static class ColorTools
{
    /// <summary>Picks the most prominent vivid hue of an image (measured on a tiny copy), as a usable accent.</summary>
    public static Color? Dominant(BitmapSource? src)
    {
        if (src == null) return null;
        try
        {
            BitmapSource small = src;
            double scale = 48.0 / Math.Max(src.PixelWidth, src.PixelHeight);
            if (scale < 1) small = new TransformedBitmap(src, new ScaleTransform(scale, scale));
            var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            var px = new byte[w * h * 4];
            bgra.CopyPixels(px, w * 4, 0);
            if (ColorMath.Dominant(px) is not { } c) return null;
            var (r, g, b) = ColorMath.Normalize(c.R, c.G, c.B);
            return Color.FromRgb(r, g, b);
        }
        catch { return null; }
    }

    public static Color Mix(Color a, Color b, double t) => Color.FromArgb(
        (byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    public static Color Lighten(Color c, double t) => Mix(c, Colors.White, t);
    public static Color Darken(Color c, double t) => Mix(c, Colors.Black, t);
}
