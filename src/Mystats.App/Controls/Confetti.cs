using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mystats.App.Controls;

/// <summary>Bits of paper that burst from the middle of the element, fall and fade. It draws nothing the rest of the time.</summary>
public sealed class Confetti : FrameworkElement
{
    private static readonly DependencyProperty TimeProperty = DependencyProperty.Register(
        "Time", typeof(double), typeof(Confetti), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    private const int Count = 26;
    private const double Side = 6;
    private const double Longest = 1250;
    private const double Fall = 34;
    private const double Top = 0.55;
    private static readonly BezierEase Ease = BezierEase.Of(0.15, 0.8, 0.4, 1);

    private static readonly Brush[] Colors =
    [
        Paper(0x18, 0xA0, 0x6A), Paper(0xFF, 0x8A, 0x4C), Paper(0x4D, 0x8D, 0xFF), Paper(0xFF, 0xC8, 0x3D), Paper(0xE2, 0x55, 0x9B),
    ];

    private IReadOnlyList<Bit> _bits = [];

    /// <summary>Creates the confetti.</summary>
    public Confetti() => IsHitTestVisible = false;

    /// <summary>Throws the paper, unless Windows is set to show no animations.</summary>
    public void Burst()
    {
        if (!Glide.Animates || !IsVisible)
        {
            return;
        }

        _bits = Enumerable.Range(0, Count).Select(i => new Bit(
            (Math.PI * 2 * i / Count) + (Random.Shared.NextDouble() * 0.4),
            38 + (Random.Shared.NextDouble() * 52),
            900 + (Random.Shared.NextDouble() * (Longest - 900)),
            Colors[i % Colors.Length])).ToList();
        var run = new DoubleAnimation(0, Longest, new Duration(TimeSpan.FromMilliseconds(Longest))) { FillBehavior = FillBehavior.Stop };
        run.Completed += (_, _) => _bits = [];
        BeginAnimation(TimeProperty, run);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double time = (double)GetValue(TimeProperty);
        if (time <= 0)
        {
            return;
        }

        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        foreach (Bit bit in _bits)
        {
            double done = Ease.Ease(Math.Min(1, time / bit.Life));
            if (done >= 1)
            {
                continue;
            }

            // Out to its place first, then a little farther while it falls and fades.
            double rise = Math.Min(1, done / Top);
            double end = Math.Max(0, (done - Top) / (1 - Top));
            double reach = bit.Reach * (rise + (0.15 * end));
            double size = end > 0 ? 1 - (0.4 * end) : 0.4 + (0.6 * rise);
            var at = new Point(
                middle.X + (Math.Cos(bit.Angle) * reach),
                middle.Y + (Math.Sin(bit.Angle) * bit.Reach * rise) + (Fall * end));

            drawingContext.PushOpacity(1 - end);
            drawingContext.PushTransform(new RotateTransform(bit.Reach * ((5 * rise) + (3 * end)), at.X, at.Y));
            drawingContext.DrawRoundedRectangle(bit.Color, null, new Rect(at.X - (Side * size / 2), at.Y - (Side * size / 2), Side * size, Side * size), 1.5, 1.5);
            drawingContext.Pop();
            drawingContext.Pop();
        }
    }

    private static Brush Paper(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private sealed record Bit(double Angle, double Reach, double Life, Brush Color);
}
