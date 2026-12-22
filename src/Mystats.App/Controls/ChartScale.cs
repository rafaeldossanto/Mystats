namespace Mystats.App.Controls;

/// <summary>The value axis of a chart: a range that holds every value and round numbers to label it with.</summary>
/// <param name="Min">The bottom of the axis.</param>
/// <param name="Max">The top of the axis.</param>
/// <param name="Ticks">The labelled values, from the bottom up; the first is <paramref name="Min"/> and the last <paramref name="Max"/>.</param>
public sealed record ChartScale(double Min, double Max, IReadOnlyList<double> Ticks)
{
    /// <summary>
    /// A scale for the values: from zero, or around the values when <paramref name="zeroBased"/> is off (net worth, where the
    /// variation is what matters), with about <paramref name="steps"/> steps of 1, 2, 2.5 or 5 times a power of ten.
    /// </summary>
    public static ChartScale For(IEnumerable<double> values, bool zeroBased, int steps = 3)
    {
        ArgumentNullException.ThrowIfNull(values);
        double min = double.PositiveInfinity;
        double max = double.NegativeInfinity;
        foreach (double value in values)
        {
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        if (min > max)
        {
            return new ChartScale(0, 1, [0, 1]);
        }

        if (zeroBased)
        {
            min = Math.Min(0, min);
            max = Math.Max(0, max);
        }

        if (max - min <= 0)
        {
            // One value, or all equal: some room around it, so the line does not sit on the edge.
            double room = max == 0 ? 1 : Math.Abs(max) * 0.1;
            max += room;
            min = zeroBased ? min : min - room;
        }

        double step = Round((max - min) / Math.Max(1, steps));
        double bottom = Math.Floor((min / step) + 1e-9) * step;
        double top = Math.Ceiling((max / step) - 1e-9) * step;
        int count = (int)Math.Round((top - bottom) / step);
        return new ChartScale(bottom, top, Enumerable.Range(0, count + 1).Select(i => bottom + (i * step)).ToList());
    }

    /// <summary>Where a value sits on the axis, 0 at the bottom and 1 at the top.</summary>
    public double Position(double value) => (value - Min) / (Max - Min);

    /// <summary>The first of 1, 2, 2.5, 5 or 10 times a power of ten that is not below the value.</summary>
    private static double Round(double value)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(value)));
        double share = value / power;
        double nice = share <= 1 ? 1 : share <= 2 ? 2 : share <= 2.5 ? 2.5 : share <= 5 ? 5 : 10;
        return nice * power;
    }
}
