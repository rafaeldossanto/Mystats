using Mystats.App.Controls;
using Mystats.App.ViewModels;

namespace Mystats.Tests.App;

public class AreaLookTests
{
    [Theory]
    [InlineData(AppPage.Overview, "Overview", "AccentBrush")]
    [InlineData(AppPage.Finance, "Finance", "FinanceBrush")]
    [InlineData(AppPage.Ai, "Ai", "AiBrush")]
    [InlineData(AppPage.Sites, "Sites", "SitesBrush")]
    [InlineData(AppPage.Health, "Health", "HealthBrush")]
    [InlineData(AppPage.Calendar, "Calendar", "CalendarBrush")]
    [InlineData(AppPage.Settings, "Settings", "NeutralBrush")]
    public void Every_page_has_its_own_icon_and_accent(AppPage page, string key, string brush)
    {
        Assert.Equal(key, AreaLook.KeyOf(page));
        Assert.Equal(brush, AreaLook.BrushKey(key));
        Assert.False(System.Windows.Media.Geometry.Parse(AreaLook.IconOf(key).Lines).IsEmpty());
    }

    [Fact]
    public void Nav_items_and_strip_tiles_take_the_look_of_their_page_and_sleep_has_its_own()
    {
        var status = new AreaStatus(AreaStatusKind.Ok, "ok");

        Assert.Equal("Finance", AreaLook.KeyOf(new NavItem(AppPage.Finance, "Finanças", new object())));
        Assert.Equal("Health", AreaLook.KeyOf(new StripTile("Passos", AppPage.Health, status)));
        Assert.Equal("Sleep", AreaLook.KeyOf(new StripTile("Sono", AppPage.Health, status)));
        Assert.Equal("Neutral", AreaLook.KeyOf(null));
        string[] keys = ["Overview", "Finance", "Ai", "Sites", "Health", "Sleep", "Calendar", "Training", "Database", "Settings", "Menu", "Panel", "Neutral"];
        Assert.Equal(keys.Length, keys.Select(k => AreaLook.IconOf(k).Lines).Distinct().Count());
    }

    [Fact]
    public void An_area_lends_its_colour_and_a_page_without_one_is_orange()
    {
        Assert.Equal(AreaLook.ColorsOf("Ai"), AreaLook.ColorsOf("Settings"));
        Assert.Equal(AreaLook.ColorsOf("Health"), AreaLook.ColorsOf("Training"));
        Assert.Equal(6, new[] { "Finance", "Ai", "Sites", "Health", "Sleep", "Calendar" }.Select(k => AreaLook.ColorsOf(k).Light).Distinct().Count());
    }

    [Theory]
    [InlineData(AreaStatusKind.Ok, "GoodBrush", 0)]
    [InlineData(AreaStatusKind.Running, "AccentBrush", 0)]
    [InlineData(AreaStatusKind.NotConfigured, "WarnMarkBrush", 1)]
    [InlineData(AreaStatusKind.Error, "BadBrush", 2)]
    [InlineData(AreaStatusKind.Disabled, "MutedBrush", 0)]
    [InlineData(SiteState.Down, "BadBrush", 2)]
    [InlineData(Tone.Warning, "WarnMarkBrush", 1)]
    public void The_shape_of_a_mark_says_the_state_as_well_as_its_colour(object state, string brush, int trouble) =>
        Assert.Equal((brush, trouble), StateMark.LookOf(state));

    [Fact]
    public void The_app_carries_its_font_and_the_license()
    {
        using Stream packed = typeof(AreaLook).Assembly.GetManifestResourceStream("Mystats.App.g.resources")!;
        using var reader = new System.Resources.ResourceReader(packed);
        List<string> fonts = reader.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key).Where(k => k.StartsWith("fonts/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["fonts/hankengrotesk-bold.ttf", "fonts/hankengrotesk-medium.ttf", "fonts/hankengrotesk-regular.ttf", "fonts/hankengrotesk-semibold.ttf", "fonts/ofl.txt"], fonts);
    }

    [Fact]
    public void An_ai_keeps_its_colour_wherever_it_is_in_the_list()
    {
        Assert.Equal(Palette.Of("codex", 0), Palette.Of("codex", 2));
        Assert.Equal(5, new[] { Palette.Of("claude", 0), Palette.Of("codex", 1), Palette.Of("gemini", 2), Palette.Of("outra", 0), Palette.Of("mais-uma", 1) }.Distinct().Count());
    }

    [Fact]
    public void A_tooltip_with_two_facts_waits_for_both()
    {
        object? Say(params object[] values) => new FormatConverter().Convert(values, typeof(object), "{0}: {1}", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal("Finanças: atualizado agora", Say("Finanças", "atualizado agora"));
        Assert.Null(Say("Finanças", System.Windows.DependencyProperty.UnsetValue));
    }

    [Theory]
    [InlineData("passos hoje", "Passos hoje")]
    [InlineData("3 de 4", "3 de 4")]
    [InlineData("", "")]
    public void A_caption_over_the_big_number_starts_with_a_capital(string text, string expected) =>
        Assert.Equal(expected, new SentenceCaseConverter().Convert(text, typeof(string), string.Empty, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(780, 270, 3, 2)]
    [InlineData(1000, 270, 3, 3)]
    [InlineData(1000, 270, 2, 2)] // no empty column
    [InlineData(200, 270, 3, 1)]
    public void Columns_are_as_many_as_fit(double width, double least, int elements, int columns) =>
        Assert.Equal(columns, ColumnsPanel.ColumnsFor(width, least, elements));
}

public class AreaPaintTests
{
    [Fact]
    public void A_wash_blends_the_accent_over_the_card_as_an_opaque_colour()
    {
        System.Windows.Media.Color card = System.Windows.Media.Color.FromRgb(0x14, 0x1A, 0x23);
        System.Windows.Media.Color accent = System.Windows.Media.Color.FromRgb(0xFF, 0x7B, 0x8A);

        Assert.Equal(card, AreaGradientConverter.Blend(card, accent, 0));
        Assert.Equal(accent, AreaGradientConverter.Blend(card, accent, 255));
        System.Windows.Media.Color half = AreaGradientConverter.Blend(card, accent, 128);
        Assert.Equal(255, half.A);
        Assert.InRange(half.R, 0x88, 0x8B);
    }

    [Theory]
    [InlineData(0.0, 50.0, 4.0)]    // the top
    [InlineData(0.25, 96.0, 50.0)]  // a quarter: the right
    [InlineData(0.5, 50.0, 96.0)]   // half: the bottom
    [InlineData(0.75, 4.0, 50.0)]   // three quarters: the left
    [InlineData(2.0, 50.0, 4.0)]    // above 1 is clamped (a full circle)
    public void The_ring_arc_starts_at_the_top_and_runs_clockwise(double share, double x, double y)
    {
        System.Windows.Point end = ProgressRing.ArcEnd(new System.Windows.Point(50, 50), 46, share);

        Assert.Equal(x, end.X, 6);
        Assert.Equal(y, end.Y, 6);
    }
}
