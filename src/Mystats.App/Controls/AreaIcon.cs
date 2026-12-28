using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Mystats.App.Controls;

/// <summary>The icon of an area (<see cref="AreaLook.IconOf"/>), drawn as lines in the colour of the text around it.</summary>
public sealed class AreaIcon : FrameworkElement
{
    private const double Side = 20;
    private const double Dot = 2.6;

    private static readonly Dictionary<string, Geometry> Shapes = new(StringComparer.Ordinal);

    /// <summary>The area, or anything that stands for one (<see cref="AreaLook.KeyOf"/>).</summary>
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(object), typeof(AreaIcon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The colour of the lines; the colour of the text when it is not set.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(AreaIcon),
        new FrameworkPropertyMetadata(SystemColors.ControlTextBrush, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>20 px is the default size, not a local value: a size set by a template must win over it.</summary>
    static AreaIcon()
    {
        WidthProperty.OverrideMetadata(typeof(AreaIcon), new FrameworkPropertyMetadata(Side));
        HeightProperty.OverrideMetadata(typeof(AreaIcon), new FrameworkPropertyMetadata(Side));
    }

    /// <summary>The area, or anything that stands for one.</summary>
    public object? Item
    {
        get => GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    /// <summary>The colour of the lines.</summary>
    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        IconShape icon = AreaLook.IconOf(Item as string ?? AreaLook.KeyOf(Item));
        double scale = Math.Min(ActualWidth, ActualHeight) / icon.Grid;
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        drawingContext.DrawGeometry(null, Pen(icon.Line), Shape(icon.Lines));
        if (icon.Dots is not null)
        {
            drawingContext.DrawGeometry(null, Pen(Dot), Shape(icon.Dots));
        }

        drawingContext.Pop();
    }

    private Pen Pen(double thickness) => new(Foreground, thickness)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    };

    private static Geometry Shape(string data)
    {
        if (!Shapes.TryGetValue(data, out Geometry? shape))
        {
            shape = Geometry.Parse(data);
            shape.Freeze();
            Shapes[data] = shape;
        }

        return shape;
    }
}
