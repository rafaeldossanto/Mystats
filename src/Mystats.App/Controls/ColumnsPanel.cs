using System.Windows;
using System.Windows.Controls;

namespace Mystats.App.Controls;

/// <summary>Equal columns, as many as there are elements or as fit without going under <see cref="LeastWidth"/>; the rest goes on new lines.</summary>
public sealed class ColumnsPanel : Panel
{
    /// <summary>The width a column never goes under.</summary>
    public static readonly DependencyProperty LeastWidthProperty = DependencyProperty.Register(
        nameof(LeastWidth), typeof(double), typeof(ColumnsPanel), new FrameworkPropertyMetadata(260d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The most columns there are, however wide the panel is.</summary>
    public static readonly DependencyProperty MostColumnsProperty = DependencyProperty.Register(
        nameof(MostColumns), typeof(int), typeof(ColumnsPanel), new FrameworkPropertyMetadata(int.MaxValue, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The most columns there are, however wide the panel is.</summary>
    public int MostColumns
    {
        get => (int)GetValue(MostColumnsProperty);
        set => SetValue(MostColumnsProperty, value);
    }

    /// <summary>The width a column never goes under.</summary>
    public double LeastWidth
    {
        get => (double)GetValue(LeastWidthProperty);
        set => SetValue(LeastWidthProperty, value);
    }

    /// <summary>How many columns a width has room for.</summary>
    internal static int ColumnsFor(double width, double least, int elements) =>
        double.IsFinite(width) ? Math.Clamp((int)Math.Floor(width / Math.Max(1, least)), 1, Math.Max(1, elements)) : Math.Max(1, elements);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        int columns = ColumnsFor(availableSize.Width, LeastWidth, Math.Min(InternalChildren.Count, MostColumns));
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width / columns : LeastWidth;
        double height = 0;
        for (int first = 0; first < InternalChildren.Count; first += columns)
        {
            height += Tallest(first, columns, child => child.Measure(new Size(width, double.PositiveInfinity)));
        }

        return new Size(width * columns, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = ColumnsFor(finalSize.Width, LeastWidth, Math.Min(InternalChildren.Count, MostColumns));
        double width = finalSize.Width / columns;
        double top = 0;
        for (int first = 0; first < InternalChildren.Count; first += columns)
        {
            double height = Tallest(first, columns, null);
            for (int i = first; i < Math.Min(first + columns, InternalChildren.Count); i++)
            {
                InternalChildren[i].Arrange(new Rect((i - first) * width, top, width, height));
            }

            top += height;
        }

        return finalSize;
    }

    private double Tallest(int first, int columns, Action<UIElement>? before)
    {
        double height = 0;
        for (int i = first; i < Math.Min(first + columns, InternalChildren.Count); i++)
        {
            before?.Invoke(InternalChildren[i]);
            height = Math.Max(height, InternalChildren[i].DesiredSize.Height);
        }

        return height;
    }
}
