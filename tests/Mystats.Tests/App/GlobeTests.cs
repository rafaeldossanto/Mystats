using System.Runtime.ExceptionServices;
using System.Windows.Media;
using Mystats.App.Controls;
using Mystats.App.Formatting;

namespace Mystats.Tests.App;

public class GlobeTests
{
    // A control only lives on a thread like the one of the window.
    private static void OnSta(Action test)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }

    [Fact]
    public void The_place_in_front_is_in_the_middle_and_its_opposite_on_the_far_side()
    {
        var front = new GlobePlace(-14, -52);

        (double x, double y, double depth) = GlobeView.Project(front, front);
        (_, _, double behind) = GlobeView.Project(new GlobePlace(14, 128), front);

        Assert.Equal((0, 0, 1), (Math.Round(x, 9), Math.Round(y, 9), Math.Round(depth, 9)));
        Assert.Equal(-1, behind, 9);
    }

    [Fact]
    public void East_is_on_the_right_and_north_is_up()
    {
        var front = new GlobePlace(0, 0);

        Assert.True(GlobeView.Project(new GlobePlace(0, 30), front) is { X: > 0.49 and < 0.51, Y: 0 });
        Assert.True(GlobeView.Project(new GlobePlace(30, 0), front).Y is > 0.49 and < 0.51);
        Assert.True(GlobeView.Project(new GlobePlace(0, 100), front).Depth < 0);
    }

    [Theory]
    [InlineData(-190, 170)]
    [InlineData(180, -180)]
    [InlineData(725, 5)]
    [InlineData(-52, -52)]
    public void A_longitude_stays_between_the_two_sides_of_the_date_line(double longitude, double expected) =>
        Assert.Equal(expected, GlobeView.Wrap(longitude), 9);

    [Fact]
    public void It_turns_by_the_shorter_side()
    {
        var japan = new GlobePlace(36, 138);
        var alaska = new GlobePlace(60, -150);

        Assert.Equal(japan, GlobeView.Between(japan, alaska, 0));
        Assert.Equal(alaska, GlobeView.Between(japan, alaska, 1));

        // 72 degrees over the Pacific, not 288 over Europe.
        GlobePlace half = GlobeView.Between(japan, alaska, 0.5);
        Assert.Equal((48, 174), (Math.Round(half.Latitude, 6), Math.Round(half.Longitude, 6)));
    }

    [Fact]
    public void The_area_of_a_point_follows_its_share_and_the_smallest_is_still_seen()
    {
        double least = GlobeView.PointRadius(0);

        Assert.True(least > 1);
        Assert.Equal((GlobeView.PointRadius(1) - least) / 2, GlobeView.PointRadius(0.25) - least, 9);
        Assert.Equal(GlobeView.PointRadius(1), GlobeView.PointRadius(7));
    }

    [Fact]
    public void It_starts_with_the_largest_point_in_front_and_turns_until_a_country_is_picked() => OnSta(() =>
    {
        var brazil = new GlobePoint(new GlobePlace(-10, -53), "Brasil", "90", 1);
        var japan = new GlobePoint(new GlobePlace(36, 138), "Japão", "10", 0.1);
        var globe = new GlobeView { Points = [brazil, japan] };
        Assert.Equal(brazil.Place, globe.Front);

        globe.Advance(1);
        Assert.Equal(-46, globe.Front.Longitude, 6);

        // New figures of the same countries do not make it jump back.
        globe.Points = [brazil, japan];
        Assert.Equal(-46, globe.Front.Longitude, 6);

        globe.TurnTo(japan);
        globe.Advance(2);
        Assert.Equal((36, 138), (Math.Round(globe.Front.Latitude, 6), Math.Round(globe.Front.Longitude, 6)));
        globe.Advance(1);
        Assert.Equal(138, globe.Front.Longitude, 6); // rests on it before it goes on
        globe.Advance(10);
        globe.Advance(1);
        Assert.NotEqual(138, globe.Front.Longitude);
    });

    [Theory]
    [InlineData(-10, -53, true)] // Brazil
    [InlineData(39, -98, true)] // United States
    [InlineData(47, 3, true)] // France
    [InlineData(-25, 134, true)] // Australia
    [InlineData(0, -30, false)] // the Atlantic
    [InlineData(20, -150, false)] // the Pacific
    [InlineData(-35, 80, false)] // the Indian Ocean
    public void The_dots_are_where_the_land_is(double latitude, double longitude, bool land)
    {
        bool found = GlobeLand.Dots.Any(d => Math.Abs(d.Latitude - latitude) < 2.5 && Math.Abs(GlobeView.Wrap(d.Longitude - longitude)) < 2.5);
        Assert.Equal(land, found);
    }

    [Fact]
    public void The_land_is_painted_only_inside_the_globe()
    {
        const int size = 120;
        var pixels = new byte[size * size * 4];

        GlobeView.PaintLand(pixels, size, new GlobePlace(-10, -53), 1, Colors.White);

        Assert.Contains(pixels, p => p > 0);
        foreach ((int x, int y) in new[] { (0, 0), (size - 1, 0), (0, size - 1), (size - 1, size - 1) })
        {
            Assert.Equal(0, pixels[(((y * size) + x) * 4) + 3]);
        }
    }

    [Fact]
    public void Every_country_has_a_name_and_a_place()
    {
        Assert.True(Countries.All.Count > 240);
        Assert.All(Countries.All, c =>
        {
            Assert.Matches("^[A-Z]{2}$", c.Code);
            Assert.NotEmpty(c.Name);
            Assert.InRange(c.Latitude, -90, 90);
            Assert.InRange(c.Longitude, -180, 180);
        });
        Assert.Equal(Countries.All.Count, Countries.All.Select(c => c.Name).Distinct().Count());
        Assert.True(Countries.Find("BR") is { Name: "Brasil", Latitude: < 0 and > -20, Longitude: < -45 and > -60 });
    }

    [Fact]
    public void A_code_that_is_not_a_place_has_a_name_and_no_point()
    {
        Assert.Null(Countries.Find("T1"));
        Assert.Equal("Rede Tor", Countries.NameOf("T1"));
        Assert.Equal("Origem desconhecida", Countries.NameOf("XX"));
        Assert.Equal("Estados Unidos", Countries.NameOf("US"));
    }
}
