using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Mystats.App.Formatting;

namespace Mystats.App.Controls;

/// <summary>
/// The icon of a subscription, drawn as big as the element and like the icon of an app: a rounded tile with a soft shadow and the
/// service's symbol in its colors, or a letter.
/// </summary>
public sealed class SubscriptionIcon : FrameworkElement
{
    /// <summary>What it looks like.</summary>
    public static readonly DependencyProperty LookProperty = DependencyProperty.Register(
        nameof(Look), typeof(SubscriptionLook), typeof(SubscriptionIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Corner = 0.24;
    private const int ShadowSteps = 4;
    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(0x0E, 0, 0, 0)));
    private static readonly Pen LightEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x24, 0, 0, 0)), 0.7));
    private static readonly Pen DarkEdge = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x2B, 0xFF, 0xFF, 0xFF)), 0.7));
    private static readonly Typeface Letters = new(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary>What it looks like.</summary>
    public SubscriptionLook? Look
    {
        get => (SubscriptionLook?)GetValue(LookProperty);
        set => SetValue(LookProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        if (Look is not { } look || side <= 0)
        {
            return;
        }

        var tile = new Rect((ActualWidth - side) / 2, (ActualHeight - side) / 2, side, side);
        double corner = side * Corner;
        for (int i = ShadowSteps; i > 0; i--)
        {
            double grow = side * 0.014 * i;
            Rect under = Rect.Inflate(tile, grow, grow);
            under.Offset(0, side * 0.035);
            drawingContext.DrawRoundedRectangle(Shadow, null, under, corner + grow, corner + grow);
        }

        drawingContext.DrawRoundedRectangle(look.TileBrush, null, tile, corner, corner);
        if (look.Symbol is { } symbol)
        {
            drawingContext.PushClip(new RectangleGeometry(tile, corner, corner));
            drawingContext.PushTransform(new MatrixTransform(Fit(symbol.Bounds, tile, look.Share)));
            drawingContext.DrawDrawing(symbol);
            drawingContext.Pop();
            drawingContext.Pop();
        }
        else
        {
            var letter = new FormattedText(
                look.Letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Letters, side * 0.56, System.Windows.Media.Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(letter, new Point(tile.X + ((side - letter.Width) / 2), tile.Y + ((side - letter.Height) / 2)));
        }

        drawingContext.DrawRoundedRectangle(null, look.IsLight ? LightEdge : DarkEdge, Rect.Inflate(tile, -0.35, -0.35), corner - 0.35, corner - 0.35);
    }

    /// <summary>What takes a symbol to the middle of the tile, its longer side being a share of the tile's.</summary>
    internal static Matrix Fit(Rect symbol, Rect tile, double share)
    {
        double scale = tile.Width * share / Math.Max(symbol.Width, symbol.Height);
        return new Matrix(
            scale, 0, 0, scale,
            tile.X + (tile.Width / 2) - (scale * (symbol.X + (symbol.Width / 2))),
            tile.Y + (tile.Height / 2) - (scale * (symbol.Y + (symbol.Height / 2))));
    }

    private static T Frozen<T>(T value)
        where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
