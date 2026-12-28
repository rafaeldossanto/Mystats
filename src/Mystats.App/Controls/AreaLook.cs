using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>The colours of an area (<see cref="AreaLook.ColorsOf"/>).</summary>
/// <param name="Light">Its light on small marks: the bar of the menu, the meters, the filled buttons.</param>
/// <param name="Sky">The same light in the sky, a little stronger.</param>
/// <param name="Deep">The dark end of the sky and of its card.</param>
/// <param name="Card">The bright end of its card on the overview.</param>
/// <param name="Chart">Its data, dark enough to be read on the page as a filled shape.</param>
public sealed record AreaColors(Color Light, Color Sky, Color Deep, Color Card, Color Chart);

/// <summary>An icon as path data.</summary>
/// <param name="Lines">What is drawn with the pen.</param>
/// <param name="Dots">What is drawn with a thicker one, or <c>null</c>.</param>
/// <param name="Grid">The side of the square it was drawn in.</param>
/// <param name="Line">How thick the pen is, on that square.</param>
public sealed record IconShape(string Lines, string? Dots = null, double Grid = 20, double Line = 1.6);

/// <summary>
/// The icon and the colours of an area. One area is open at a time and lends its colour to the light of the window
/// (<see cref="AreaLight"/>, <see cref="HorizonSky"/>); the rest of the screen stays neutral.
/// </summary>
public static class AreaLook
{
    // Orange is the light of the AI and of every page that belongs to no area.
    private static readonly AreaColors Orange = Of(0xFF9A4D, 0xFF8A35, 0x6A2400, 0xC4540F, 0xE0763A);
    private static readonly AreaColors Green = Of(0x43D6A0, 0x43D6A0, 0x07392B, 0x1B8C66, 0x2FA877);
    private static readonly AreaColors Blue = Of(0x62AFFF, 0x4A9DFF, 0x0C2C60, 0x2A6FC6, 0x3F93E6);
    private static readonly AreaColors Red = Of(0xFF7D8D, 0xFF6A7C, 0x5C0D20, 0xC23350, 0xE2596D);
    private static readonly AreaColors Violet = Of(0xA3A1FF, 0x8583FF, 0x201D56, 0x5753B0, 0x7F7CE0);
    private static readonly AreaColors Orchid = Of(0xE79BE8, 0xD56BDB, 0x43124A, 0x8E3A96, 0xB85FC0);

    /// <summary>The area a bound object stands for: an <see cref="AppPage"/>, a nav item, an area or a strip tile.</summary>
    public static string KeyOf(object? item) => item switch
    {
        StripTile { Title: "Sono" } => "Sleep",
        StripTile tile => KeyOf(tile.Page),
        AreaViewModel area => KeyOf(area.Page),
        NavItem nav => KeyOf(nav.Page),
        SettingsSection section => KeyOf(section.Area),
        AppPage.Finance or SettingsArea.Finance => "Finance",
        AppPage.Ai or SettingsArea.Ai => "Ai",
        AppPage.Sites or SettingsArea.Sites => "Sites",
        AppPage.Health or SettingsArea.Health => "Health",
        AppPage.Calendar => "Calendar",
        SettingsArea.Training => "Training",
        SettingsArea.Database => "Database",
        AppPage.Settings or SettingsArea.General => "Settings",
        AppPage.Overview => "Overview",
        _ => "Neutral",
    };

    /// <summary>The icon of an area key, drawn as lines by <see cref="AreaIcon"/>.</summary>
    public static IconShape IconOf(string key) => key switch
    {
        // A house, a payment card, a brain (drawn by the owner), a globe, a heart, a moon, a calendar with a marked day,
        // someone running, a disk and a gear.
        "Overview" => new("M3,9.5 L10,3.5 L17,9.5 V16.5 H12 V12 H8 V16.5 H3 Z"),
        "Finance" => new("M4.5,4.5 H15.5 A2,2 0 0 1 17.5,6.5 V13.5 A2,2 0 0 1 15.5,15.5 H4.5 A2,2 0 0 1 2.5,13.5 V6.5 A2,2 0 0 1 4.5,4.5 Z M2.5,8.2 H17.5 M5.5,12.5 H8.5"),
        "Ai" => new(Brain, Grid: 24, Line: 1.9),
        "Sites" => new("M10,2.7 A7.3,7.3 0 1 1 10,17.3 A7.3,7.3 0 1 1 10,2.7 Z M2.7,10 H17.3 M10,2.7 C12.6,5 13,7.3 13,10 C13,12.7 12.6,15 10,17.3 C7.4,15 7,12.7 7,10 C7,7.3 7.4,5 10,2.7 Z"),
        "Health" => new("M10,16.5 C10,16.5 2.8,12.4 2.8,7.6 A3.7,3.7 0 0 1 10,6.2 A3.7,3.7 0 0 1 17.2,7.6 C17.2,12.4 10,16.5 10,16.5 Z"),
        "Sleep" => new("M16.5,12 A7,7 0 0 1 8,3.5 A7,7 0 1 0 16.5,12 Z"),
        "Calendar" => new("M5,4.2 H15 A2,2 0 0 1 17,6.2 V14.8 A2,2 0 0 1 15,16.8 H5 A2,2 0 0 1 3,14.8 V6.2 A2,2 0 0 1 5,4.2 Z M3,8.2 H17 M6.8,2.6 V5.4 M13.2,2.6 V5.4", "M13,12.9 V12.95"),
        "Training" => new("M10.8,4 A1.7,1.7 0 1 0 14.2,4 A1.7,1.7 0 1 0 10.8,4 Z M4,9 L7.5,6.5 L11.5,7.3 L9.2,11.5 L12.2,13.7 L11.5,17.7 M9,11.5 L7.5,14.5 L4,15 M11.5,7.3 L13.2,9.7 L16,10"),
        "Database" => new("M3.5,5.2 A6.5,2.5 0 1 1 16.5,5.2 A6.5,2.5 0 1 1 3.5,5.2 Z M3.5,5.2 V14.8 A6.5,2.5 0 0 0 16.5,14.8 V5.2 M3.5,10 A6.5,2.5 0 0 0 16.5,10"),
        "Settings" => new(Gear),

        // The button of the side menu (a window with a bar on its left) and the panel, four tiles.
        "Menu" => new("M5,3.8 H15 A2,2 0 0 1 17,5.8 V14.2 A2,2 0 0 1 15,16.2 H5 A2,2 0 0 1 3,14.2 V5.8 A2,2 0 0 1 5,3.8 Z M8,3.8 V16.2"),
        "Panel" => new("M4.4,3.4 H7.4 A1,1 0 0 1 8.4,4.4 V7.4 A1,1 0 0 1 7.4,8.4 H4.4 A1,1 0 0 1 3.4,7.4 V4.4 A1,1 0 0 1 4.4,3.4 Z M12.6,3.4 H15.6 A1,1 0 0 1 16.6,4.4 V7.4 A1,1 0 0 1 15.6,8.4 H12.6 A1,1 0 0 1 11.6,7.4 V4.4 A1,1 0 0 1 12.6,3.4 Z M4.4,11.6 H7.4 A1,1 0 0 1 8.4,12.6 V15.6 A1,1 0 0 1 7.4,16.6 H4.4 A1,1 0 0 1 3.4,15.6 V12.6 A1,1 0 0 1 4.4,11.6 Z M12.6,11.6 H15.6 A1,1 0 0 1 16.6,12.6 V15.6 A1,1 0 0 1 15.6,16.6 H12.6 A1,1 0 0 1 11.6,15.6 V12.6 A1,1 0 0 1 12.6,11.6 Z"),
        _ => new("M10,2.7 A7.3,7.3 0 1 1 10,17.3 A7.3,7.3 0 1 1 10,2.7 Z M10,9.4 V13.6", "M10,6.5 V6.55"),
    };

    /// <summary>The resource key of the accent brush of an area key.</summary>
    public static string BrushKey(string key) => key switch
    {
        "Finance" => "FinanceBrush",
        "Ai" => "AiBrush",
        "Sites" => "SitesBrush",
        "Health" or "Training" => "HealthBrush",
        "Sleep" => "SleepBrush",
        "Calendar" => "CalendarBrush",
        "Overview" => "AccentBrush",
        _ => "NeutralBrush",
    };

    /// <summary>The colours of an area key.</summary>
    public static AreaColors ColorsOf(string key) => key switch
    {
        "Finance" => Green,
        "Sites" => Blue,
        "Health" or "Training" => Red,
        "Sleep" => Violet,
        "Calendar" => Orchid,
        _ => Orange,
    };

    private const string Brain =
        "M12,5.25 A3.13,3.13 0 0 0 5.74,5.25 V5.83 A4.12,4.12 0 0 0 3.14,12.05 A3.94,3.94 0 0 0 4.63,18.14 A3.69,3.69 0 0 0 12,18.4 Z "
        + "M12,5.25 A3.13,3.13 0 0 1 18.26,5.25 V5.83 A4.12,4.12 0 0 1 20.86,12.05 A3.94,3.94 0 0 1 19.37,18.14 A3.69,3.69 0 0 1 12,18.4 "
        + "M12,7.2 C12,9.2 10.68,10.65 8.6,10.9 M12,7.2 C12,9.2 13.32,10.65 15.4,10.9 M4.63,18.14 A3.34,3.34 0 0 1 7.67,14.88 M19.37,18.14 A3.34,3.34 0 0 0 16.33,14.88";

    // Eight teeth around a ring, and the hole in the middle.
    private const string Gear =
        "M8.68,4.04 L8.87,1.98 A8.1,8.1 0 0 1 11.13,1.98 L11.32,4.04 A6.1,6.1 0 0 1 13.28,4.86 L14.87,3.53 A8.1,8.1 0 0 1 16.47,5.13 L15.14,6.72 "
        + "A6.1,6.1 0 0 1 15.96,8.68 L18.02,8.87 A8.1,8.1 0 0 1 18.02,11.13 L15.96,11.32 A6.1,6.1 0 0 1 15.14,13.28 L16.47,14.87 A8.1,8.1 0 0 1 14.87,16.47 "
        + "L13.28,15.14 A6.1,6.1 0 0 1 11.32,15.96 L11.13,18.02 A8.1,8.1 0 0 1 8.87,18.02 L8.68,15.96 A6.1,6.1 0 0 1 6.72,15.14 L5.13,16.47 "
        + "A8.1,8.1 0 0 1 3.53,14.87 L4.86,13.28 A6.1,6.1 0 0 1 4.04,11.32 L1.98,11.13 A8.1,8.1 0 0 1 1.98,8.87 L4.04,8.68 A6.1,6.1 0 0 1 4.86,6.72 "
        + "L3.53,5.13 A8.1,8.1 0 0 1 5.13,3.53 L6.72,4.86 A6.1,6.1 0 0 1 8.68,4.04 Z M10,7.4 A2.6,2.6 0 1 1 10,12.6 A2.6,2.6 0 1 1 10,7.4 Z";

    private static AreaColors Of(int light, int sky, int deep, int card, int chart) => new(Rgb(light), Rgb(sky), Rgb(deep), Rgb(card), Rgb(chart));

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
}

/// <summary>An area to its accent brush.</summary>
public sealed class AreaAccentConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Brushes.Get(AreaLook.BrushKey(AreaLook.KeyOf(value)));

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>An area to the colour of its data (<see cref="AreaColors.Chart"/>), which reads on white too. Built once per area.</summary>
public sealed class AreaDataConverter : IValueConverter
{
    private readonly Dictionary<string, Brush> _cache = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string key = AreaLook.KeyOf(value);
        if (!_cache.TryGetValue(key, out Brush? brush))
        {
            brush = new SolidColorBrush(AreaLook.ColorsOf(key).Chart);
            brush.Freeze();
            _cache[key] = brush;
        }

        return brush;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>An area to the background of its card on the overview: from its bright colour, top left, to its deep one. Built once per area.</summary>
public sealed class AreaGradientConverter : IValueConverter
{
    // A 118-degree gradient over a card of 300 x 172, as fractions of the card, deep from 80% on.
    private static readonly System.Windows.Point From = new(-0.009, 0.029);
    private static readonly System.Windows.Point To = new(1.009, 0.971);

    private readonly Dictionary<string, Brush> _cache = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        string key = AreaLook.KeyOf(value);
        if (!_cache.TryGetValue(key, out Brush? brush))
        {
            AreaColors colors = AreaLook.ColorsOf(key);
            brush = new LinearGradientBrush([new GradientStop(colors.Card, 0), new GradientStop(colors.Deep, 0.8)], From, To);
            brush.Freeze();
            _cache[key] = brush;
        }

        return brush;
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

    /// <summary><paramref name="top"/> laid over <paramref name="bottom"/> with <paramref name="alpha"/>, as an opaque colour.</summary>
    public static Color Blend(Color bottom, Color top, byte alpha)
    {
        double a = alpha / 255.0;
        byte Mix(byte b, byte t) => (byte)Math.Round((b * (1 - a)) + (t * a));
        return Color.FromRgb(Mix(bottom.R, top.R), Mix(bottom.G, top.G), Mix(bottom.B, top.B));
    }
}
