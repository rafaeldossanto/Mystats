using System.Windows;
using Mystats.App.Controls;

namespace Mystats.Tests.App;

public class ChartTests
{
    [Theory]
    [InlineData(new double[] { 3, 40, 87 }, true, 0, 100)]
    [InlineData(new double[] { 1040, 1100 }, false, 1040, 1100)]
    [InlineData(new double[] { -30, 60 }, true, -50, 100)]
    [InlineData(new double[] { 0, 0 }, true, 0, 1)]
    [InlineData(new double[0], true, 0, 1)]
    public void The_axis_holds_every_value_with_round_labels(double[] values, bool zeroBased, double min, double max)
    {
        ChartScale scale = ChartScale.For(values, zeroBased);

        Assert.Equal((min, max), (scale.Min, scale.Max));
        Assert.Equal(min, scale.Ticks[0]);
        Assert.Equal(max, scale.Ticks[^1], 6);
        Assert.InRange(scale.Ticks.Count, 2, 6);
        Assert.Equal(0.5, scale.Position((min + max) / 2), 6);
    }

    [Fact]
    public void A_flat_line_that_does_not_start_at_zero_gets_room_on_both_sides()
    {
        ChartScale scale = ChartScale.For([500, 500], zeroBased: false);
        Assert.True(scale.Min < 500 && scale.Max > 500);
    }

    [Fact]
    public void The_pointer_picks_the_nearest_point_or_the_column_under_it()
    {
        var plot = new Rect(100, 0, 300, 100);

        Assert.Equal(1, ChartView.IndexAt(170, plot, 4, columns: false));
        Assert.Equal(0, ChartView.IndexAt(170, plot, 4, columns: true));
        Assert.Equal(1, ChartView.IndexAt(180, plot, 4, columns: true));
        Assert.Equal(0, ChartView.IndexAt(0, plot, 4, columns: true));
        Assert.Equal(3, ChartView.IndexAt(999, plot, 4, columns: false));
        Assert.Equal(-1, ChartView.IndexAt(170, plot, 0, columns: false));
    }

    [Fact]
    public void Small_bars_show_only_as_many_days_as_fit()
    {
        Assert.Equal(0, MiniBars.Fits(0));
        Assert.True(MiniBars.Fits(50) is > 4 and < 30);
        Assert.True(MiniBars.Fits(100) > MiniBars.Fits(50));
    }
}
