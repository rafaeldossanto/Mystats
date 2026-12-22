using System.Windows;
using System.Windows.Media;

namespace Mystats.App.Controls;

/// <summary>
/// The small bars beside a figure: one per day, from zero, quiet except for the last one, which is the figure's day. Shows as
/// many of the latest values as fit. Only for counts (visits, tokens, steps): a level such as net worth uses a
/// <see cref="Sparkline"/>, because bars that do not start at zero would mislead.
/// </summary>
public sealed class MiniBars : FrameworkElement
{
    private const double Gap = 2.5;
    private const double MinBar = 3;
    private const double MaxBar = 7;

    /// <summary>The values, oldest first.</summary>
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(MiniBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The bar color.</summary>
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Color), typeof(MiniBars),
        new FrameworkPropertyMetadata(Color.FromRgb(0x5B, 0x7B, 0xFF), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The values, oldest first.</summary>
    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    /// <summary>The bar color.</summary>
    public Color Stroke
    {
        get => (Color)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    /// <summary>How many bars fit in a width.</summary>
    internal static int Fits(double width) => Math.Max(0, (int)Math.Floor((width + Gap) / (MinBar + Gap)));

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double width = ActualWidth;
        double height = ActualHeight;
        if (Values is not { Count: > 1 } values || width < MinBar || height <= 4)
        {
            return;
        }

        IReadOnlyList<double> shown = values.TakeLast(Fits(width)).ToList();
        double max = shown.Max();
        double bar = Math.Min(MaxBar, ((width + Gap) / shown.Count) - Gap);
        var last = new SolidColorBrush(Stroke);
        var rest = new SolidColorBrush(Color.FromArgb(0x52, Stroke.R, Stroke.G, Stroke.B));
        last.Freeze();
        rest.Freeze();
        for (int i = 0; i < shown.Count; i++)
        {
            double tall = max <= 0 ? 2 : Math.Max(2, height * Math.Max(0, shown[i]) / max);
            drawingContext.DrawRoundedRectangle(
                i == shown.Count - 1 ? last : rest, null, new Rect(i * (bar + Gap), height - tall, bar, tall), 1.5, 1.5);
        }
    }
}
