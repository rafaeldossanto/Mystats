using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Mystats.App.Controls;

/// <summary>
/// The soft shadow a card of the overview throws on the ground: narrower than the card, below it and wide of blur. It is worked
/// out once, when first shown, as a small picture (a live blur would be worked out again on every frame of the slide).
/// </summary>
public sealed class CardShadow : FrameworkElement
{
    private const double Inset = 16;
    private const double Depth = 26;
    private const double Blur = 15;
    private const double Darkness = 0.75;
    private const double Reach = 3 * Blur;
    private const int Coarse = 2;

    private static readonly Dictionary<Size, ImageSource> Shadows = [];

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        if (ActualWidth <= 2 * Inset || ActualHeight <= 2 * Inset)
        {
            return;
        }

        var size = new Size(Math.Round(ActualWidth), Math.Round(ActualHeight));
        if (!Shadows.TryGetValue(size, out ImageSource? shadow))
        {
            Shadows[size] = shadow = Paint(size);
        }

        drawingContext.DrawImage(shadow, Place(size));
    }

    private static Rect Place(Size card) => new(
        Inset - Reach, Inset + Depth - Reach, card.Width - (2 * Inset) + (2 * Reach), card.Height - (2 * Inset) + (2 * Reach));

    private static BitmapSource Paint(Size card)
    {
        Rect place = Place(card);
        int width = (int)Math.Ceiling(place.Width / Coarse);
        int height = (int)Math.Ceiling(place.Height / Coarse);
        double[] across = Edge(width, place.Width);
        double[] down = Edge(height, place.Height);
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels[(((y * width) + x) * 4) + 3] = (byte)Math.Round(255 * Darkness * across[x] * down[y]);
            }
        }

        BitmapSource picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        picture.Freeze();
        return picture;
    }

    // How much of a blurred bar, that ends Reach before both ends of this length, covers each point.
    private static double[] Edge(int points, double length)
    {
        var share = new double[points];
        for (int i = 0; i < points; i++)
        {
            double at = (i + 0.5) * length / points;
            share[i] = Rise((at - Reach) / Blur) - Rise((at - (length - Reach)) / Blur);
        }

        return share;
    }

    // The normal distribution, by a logistic curve that stays within 1% of it.
    private static double Rise(double deviations) => 1 / (1 + Math.Exp(-1.702 * deviations));
}
