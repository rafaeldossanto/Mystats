using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>Visible when the bound bool is <c>false</c>.</summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the bound enum value's name equals the converter parameter.</summary>
public sealed class EnumEqualsVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.Equals(value?.ToString(), parameter?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the bound text is not empty.</summary>
public sealed class StringNotEmptyVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string { Length: > 0 } ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the bound value is not <c>null</c>.</summary>
public sealed class NotNullVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible only for <c>null</c>.</summary>
public sealed class NullVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is null ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The width of a page's content: the room the scroll viewer has, less the margins, and never under what the tables need.</summary>
public sealed class PageWidthConverter : IValueConverter
{
    private const double Margins = 52;
    private const double Least = 730; // the page of the smallest window

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Math.Max(Least, (value is double width ? width : 0) - Margins);

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Whether a width is under the converter parameter, for what a narrow page leaves out.</summary>
public sealed class NarrowerThanConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is double width && width < System.Convert.ToDouble(parameter, CultureInfo.InvariantCulture);

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Several values in the text of the converter parameter ("{0}: {1}"), for a tooltip: a binding formats only what goes to a text.</summary>
public sealed class FormatConverter : IMultiValueConverter
{
    /// <inheritdoc />
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.Contains(System.Windows.DependencyProperty.UnsetValue) ? null : string.Format(CultureInfo.CurrentCulture, (string)parameter, values);

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A text with its first letter in upper case: a caption that follows a figure on a card stands alone over the big number.</summary>
public sealed class SentenceCaseConverter : IValueConverter
{
    /// <inheritdoc />
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is string { Length: > 0 } text ? char.ToUpper(text[0], CultureInfo.CurrentCulture) + text[1..] : value;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The opposite of a boolean.</summary>
public sealed class NotConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value is not true;
}

/// <summary>Looks up a theme brush by key.</summary>
internal static class Brushes
{
    public static Brush Get(string key) => (Brush)Application.Current.Resources[key];
}

/// <summary><see cref="Tone"/> to a text brush.</summary>
public sealed class ToneBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Brushes.Get(value switch
    {
        Tone.Good => "GoodBrush",
        Tone.Warning => "WarnBrush",
        Tone.Bad => "BadBrush",
        Tone.Accent => "AccentBrush",
        _ => "TextBrush",
    });

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The <see cref="Tone"/> of a limit to the colour of its meter: the light of the page until it starts to fill up.</summary>
public sealed class MeterBrushConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Brushes.Get(value switch
    {
        Tone.Warning => "WarnMarkBrush",
        Tone.Bad => "BadBrush",
        _ => "AccentBrush",
    });

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary><see cref="Tone"/> to a text brush for text in the sky, where the light takes the colour out of the usual tones.</summary>
public sealed class SkyToneConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Brushes.Get(value switch
    {
        Tone.Good => "SkyGoodBrush",
        Tone.Bad => "SkyBadBrush",
        _ => "SoftTextBrush",
    });

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// The colour of a square of the activity calendar (<see cref="ActivityCell"/> or <see cref="ActivityLegendCell"/>):
/// an empty square for level 0, then the colour of the metric's area getting stronger up to the last level.
/// </summary>
public sealed class ActivityBrushConverter : IValueConverter
{
    private static readonly byte[] Alphas = [0x4D, 0x85, 0xC2, 0xFF];
    private static readonly Brush Empty = Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)));
    private static readonly Color TokensColor = AreaLook.ColorsOf("Ai").Chart;
    private static readonly Color SpendingColor = AreaLook.ColorsOf("Finance").Chart;
    private static readonly Brush[] Tokens = Scale(TokensColor);
    private static readonly Brush[] Spending = Scale(SpendingColor);

    /// <summary>The colour of tokens, for the legend.</summary>
    public static Brush TokensBrush => Tokens[^1];

    /// <summary>The colour of spending, for the legend.</summary>
    public static Brush SpendingBrush => Spending[^1];

    private static readonly Dictionary<(int, int), Brush> Split = [];

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        // Both at once: the square is cut on the diagonal, tokens top left, spending bottom right.
        switch (value)
        {
            case ActivityCell { Metric: ActivityMetric.Both } both:
                return SplitBrush(both.Level, both.SpendingLevel);
            case ActivityLegendCell { Metric: ActivityMetric.Both } key:
                return SplitBrush(key.Level, key.Level);
        }

        (int level, ActivityMetric metric) = value switch
        {
            ActivityCell cell => (cell.Level, cell.Metric),
            ActivityLegendCell legend => (legend.Level, legend.Metric),
            _ => (0, ActivityMetric.Tokens),
        };
        if (level <= 0)
        {
            return Empty;
        }

        Brush[] scale = metric == ActivityMetric.Spending ? Spending : Tokens;
        return scale[Math.Min(level, scale.Length) - 1];
    }

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();

    private static Brush SplitBrush(int tokens, int spending)
    {
        if (tokens <= 0 && spending <= 0)
        {
            return Empty;
        }

        if (!Split.TryGetValue((tokens, spending), out Brush? brush))
        {
            Color top = Shade(TokensColor, tokens);
            Color bottom = Shade(SpendingColor, spending);
            brush = Freeze(new LinearGradientBrush(
                [new GradientStop(top, 0), new GradientStop(top, 0.5), new GradientStop(bottom, 0.5), new GradientStop(bottom, 1)],
                new Point(0, 0),
                new Point(1, 1)));
            Split[(tokens, spending)] = brush;
        }

        return brush;
    }

    private static Color Shade(Color color, int level) => level <= 0
        ? ((SolidColorBrush)Empty).Color
        : Color.FromArgb(Alphas[Math.Min(level, Alphas.Length) - 1], color.R, color.G, color.B);

    private static Brush[] Scale(Color color) =>
        Alphas.Select(a => Freeze(new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B)))).ToArray();

    private static Brush Freeze(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
