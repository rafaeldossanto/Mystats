using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mystats.App.Controls;

/// <summary>
/// Moves an element to where a binding says instead of jumping there: it glides, settles a hair past the end and comes back.
/// Without animations in Windows, and before the element is on screen, it is simply put in place.
/// </summary>
public static class Glide
{
    /// <summary>Distance from the element's own place, downwards.</summary>
    public static readonly DependencyProperty YProperty = Register("Y", 0d, (e, to) => Move(e, Parts(e).Shift, TranslateTransform.YProperty, to));

    /// <summary>The size: 1 is the whole of it.</summary>
    public static readonly DependencyProperty ScaleProperty = Register("Scale", 1d, (e, to) =>
    {
        Move(e, Parts(e).Size, ScaleTransform.ScaleXProperty, to);
        Move(e, Parts(e).Size, ScaleTransform.ScaleYProperty, to);
    });

    /// <summary>The opacity.</summary>
    public static readonly DependencyProperty FadeProperty = Register("Fade", 1d, (e, to) => Move(e, e, UIElement.OpacityProperty, to));

    /// <summary>The height; unlike the others it moves what is under the element too.</summary>
    public static readonly DependencyProperty HeightProperty = Register("Height", double.NaN, (e, to) => Move(e, e, FrameworkElement.HeightProperty, to));

    /// <summary>The width in pixels.</summary>
    public static readonly DependencyProperty WidthProperty = Register("Width", double.NaN, (e, to) => Move(e, e, FrameworkElement.WidthProperty, to));

    /// <summary>How long a move takes, in milliseconds.</summary>
    public static readonly DependencyProperty MillisecondsProperty = DependencyProperty.RegisterAttached(
        "Milliseconds", typeof(double), typeof(Glide), new PropertyMetadata(620d));

    /// <summary>When it turns on, the element crosses its parent once from left to right: the light over a card.</summary>
    public static readonly DependencyProperty SweepProperty = DependencyProperty.RegisterAttached(
        "Sweep", typeof(bool), typeof(Glide), new PropertyMetadata(false, OnSweepChanged));

    private const double SweepFrom = -160;
    private const double SweepTo = 433;

    private static readonly BezierEase Settle = BezierEase.Of(0.2, 0.95, 0.25, 1.05);
    private static readonly BezierEase Soft = BezierEase.Of(0.25, 0.1, 0.25, 1);

    /// <summary>Whether Windows is set to show animations.</summary>
    internal static bool Animates => SystemParameters.ClientAreaAnimation;

    /// <summary>Reads <see cref="YProperty"/>.</summary>
    public static double GetY(DependencyObject element) => (double)element.GetValue(YProperty);

    /// <summary>Writes <see cref="YProperty"/>.</summary>
    public static void SetY(DependencyObject element, double value) => element.SetValue(YProperty, value);

    /// <summary>Reads <see cref="ScaleProperty"/>.</summary>
    public static double GetScale(DependencyObject element) => (double)element.GetValue(ScaleProperty);

    /// <summary>Writes <see cref="ScaleProperty"/>.</summary>
    public static void SetScale(DependencyObject element, double value) => element.SetValue(ScaleProperty, value);

    /// <summary>Reads <see cref="FadeProperty"/>.</summary>
    public static double GetFade(DependencyObject element) => (double)element.GetValue(FadeProperty);

    /// <summary>Writes <see cref="FadeProperty"/>.</summary>
    public static void SetFade(DependencyObject element, double value) => element.SetValue(FadeProperty, value);

    /// <summary>Reads <see cref="WidthProperty"/>.</summary>
    public static double GetWidth(DependencyObject element) => (double)element.GetValue(WidthProperty);

    /// <summary>Writes <see cref="WidthProperty"/>.</summary>
    public static void SetWidth(DependencyObject element, double value) => element.SetValue(WidthProperty, value);

    /// <summary>Reads <see cref="HeightProperty"/>.</summary>
    public static double GetHeight(DependencyObject element) => (double)element.GetValue(HeightProperty);

    /// <summary>Writes <see cref="HeightProperty"/>.</summary>
    public static void SetHeight(DependencyObject element, double value) => element.SetValue(HeightProperty, value);

    /// <summary>Reads <see cref="MillisecondsProperty"/>.</summary>
    public static double GetMilliseconds(DependencyObject element) => (double)element.GetValue(MillisecondsProperty);

    /// <summary>Writes <see cref="MillisecondsProperty"/>.</summary>
    public static void SetMilliseconds(DependencyObject element, double value) => element.SetValue(MillisecondsProperty, value);

    /// <summary>Reads <see cref="SweepProperty"/>.</summary>
    public static bool GetSweep(DependencyObject element) => (bool)element.GetValue(SweepProperty);

    /// <summary>Writes <see cref="SweepProperty"/>.</summary>
    public static void SetSweep(DependencyObject element, bool value) => element.SetValue(SweepProperty, value);

    private static DependencyProperty Register(string name, double start, Action<FrameworkElement, double> apply) =>
        DependencyProperty.RegisterAttached(name, typeof(double), typeof(Glide), new PropertyMetadata(start, (d, e) =>
        {
            if (d is FrameworkElement element)
            {
                apply(element, (double)e.NewValue);
            }
        }));

    private static void Move(FrameworkElement element, IAnimatable target, DependencyProperty property, double to)
    {
        // Not a number is "as tall as what is inside" (Height with no binding), which nothing moves to or from.
        if (!element.IsLoaded || !Animates || double.IsNaN(to) || double.IsNaN((double)((DependencyObject)target).GetValue(property)))
        {
            target.BeginAnimation(property, null);
            ((DependencyObject)target).SetValue(property, to);
            return;
        }

        var move = new DoubleAnimation(to, new Duration(TimeSpan.FromMilliseconds(GetMilliseconds(element))))
        {
            EasingFunction = property == UIElement.OpacityProperty ? Soft : Settle,
        };
        move.Freeze();
        target.BeginAnimation(property, move);
    }

    private static void OnSweepChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        TranslateTransform shift = Parts(element).Shift;
        shift.X = SweepFrom;
        if (e.NewValue is not true || !element.IsLoaded || !Animates)
        {
            shift.BeginAnimation(TranslateTransform.XProperty, null);
            return;
        }

        var sweep = new DoubleAnimation(SweepFrom, SweepTo, new Duration(TimeSpan.FromSeconds(1)))
        {
            BeginTime = TimeSpan.FromMilliseconds(250),
            EasingFunction = Soft,
        };
        sweep.Freeze();
        shift.BeginAnimation(TranslateTransform.XProperty, sweep);
    }

    // The element grows or shrinks first and is then moved, so a distance is never scaled.
    private static (ScaleTransform Size, TranslateTransform Shift) Parts(FrameworkElement element)
    {
        if (element.RenderTransform is TransformGroup { IsFrozen: false, Children: [ScaleTransform size, TranslateTransform shift] })
        {
            return (size, shift);
        }

        size = new ScaleTransform();
        shift = new TranslateTransform();
        element.RenderTransform = new TransformGroup { Children = { size, shift } };
        return (size, shift);
    }
}

/// <summary>The easing of a CSS <c>cubic-bezier</c>, which may go past the end (a <see cref="KeySpline"/> may not).</summary>
public sealed class BezierEase : EasingFunctionBase
{
    private double _x1;
    private double _y1;
    private double _x2;
    private double _y2;

    /// <summary>The easing with these two control points, frozen.</summary>
    public static BezierEase Of(double x1, double y1, double x2, double y2)
    {
        var ease = new BezierEase { _x1 = x1, _y1 = y1, _x2 = x2, _y2 = y2, EasingMode = EasingMode.EaseIn };
        ease.Freeze();
        return ease;
    }

    /// <inheritdoc />
    protected override double EaseInCore(double normalizedTime)
    {
        // The curve's x only grows, so halving finds the point of this instant.
        double low = 0;
        double high = 1;
        for (int i = 0; i < 24; i++)
        {
            double middle = (low + high) / 2;
            if (Along(middle, _x1, _x2) < normalizedTime)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return normalizedTime is <= 0 or >= 1 ? normalizedTime : Along((low + high) / 2, _y1, _y2);
    }

    /// <inheritdoc />
    protected override Freezable CreateInstanceCore() => new BezierEase { _x1 = _x1, _y1 = _y1, _x2 = _x2, _y2 = _y2 };

    private static double Along(double t, double first, double second)
    {
        double rest = 1 - t;
        return (3 * rest * rest * t * first) + (3 * rest * t * t * second) + (t * t * t);
    }
}
