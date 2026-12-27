using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mystats.App.Controls;

/// <summary>The fine lines of brushed metal, made at run time (the repository holds no picture): each row has a tone of its own that wanders a little.</summary>
public static class BrushedMetal
{
    private const int Seed = 1;
    private const int MostOpaque = 40;

    /// <summary>The lines over a card.</summary>
    public static Brush Card { get; } = Paint(600, 368, 17);

    /// <summary>The lines over the wallet.</summary>
    public static Brush Wallet { get; } = Paint(644, 410, 11);

    private static Brush Paint(int width, int height, double strength)
    {
        var random = new Random(Seed);
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            double row = (random.NextDouble() - 0.5) * strength;
            double drift = 0;
            for (int x = 0; x < width; x++)
            {
                drift = (drift * 0.985) + ((random.NextDouble() - 0.5) * 0.03 * strength);
                double tone = row + drift;
                byte light = tone > 0 ? (byte)255 : (byte)0;
                int at = ((y * width) + x) * 4;
                pixels[at] = pixels[at + 1] = pixels[at + 2] = light;
                pixels[at + 3] = (byte)Math.Min(MostOpaque, Math.Abs(tone));
            }
        }

        BitmapSource picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        picture.Freeze();
        var brush = new ImageBrush(picture) { Stretch = Stretch.Fill };
        brush.Freeze();
        return brush;
    }
}
