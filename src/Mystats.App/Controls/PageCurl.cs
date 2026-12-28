using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mystats.App.Controls;

/// <summary>
/// The sheet of a desk calendar being turned: it lifts from the bottom, rolls up showing its white back, goes over the wire and
/// is gone, and the next sheet stays. Turned back, it comes down the same way. It lies over the calendar only while it moves.
/// </summary>
public sealed class PageCurl : FrameworkElement
{
    /// <summary>How far the sheet is: 0 lies flat, 1 is over the wire.</summary>
    internal static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        nameof(Progress), typeof(double), typeof(PageCurl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((PageCurl)d).ProgressChanged?.Invoke(d, EventArgs.Empty)));

    // How far down the sheet the wire reaches, in heights of the sheet.
    private const double WireShare = 0.04;

    private static readonly Duration TurnTime = new(TimeSpan.FromMilliseconds(760));

    // Where the lower edge of the roll is and how tall the roll is, in heights of the sheet, along the turn.
    private static readonly double[] Times = [0, 0.12, 0.25, 0.37, 0.5, 0.62, 0.77, 0.92, 1];
    private static readonly double[] Edges = [1, 0.76, 0.54, 0.39, 0.26, 0.15, 0.04, -0.02, -0.03];
    private static readonly double[] Rolls = [0, 0.05, 0.12, 0.24, 0.37, 0.46, 0.36, 0.2, 0];

    private static readonly Brush Back = Frozen(new LinearGradientBrush(
        [
            new GradientStop(Color.FromRgb(0xE9, 0xEA, 0xEC), 0),
            new GradientStop(Color.FromRgb(0xFA, 0xFA, 0xFB), 0.3),
            new GradientStop(Color.FromRgb(0xF1, 0xF2, 0xF3), 0.72),
            new GradientStop(Color.FromRgb(0xCD, 0xCF, 0xD3), 1),
        ],
        new Point(0, 0), new Point(0, 1)));

    private static readonly Brush ShadowBelow = Fade(0x34, new Point(0, 0), new Point(0, 1));
    private static readonly Brush ShadowAbove = Fade(0x1E, new Point(0, 1), new Point(0, 0));

    private ImageSource? _turning;
    private ImageSource? _staying;

    /// <summary>The sheet moved.</summary>
    internal event EventHandler? ProgressChanged;

    /// <summary>The turn ended and nothing of it is left on screen.</summary>
    public event EventHandler? Finished;

    /// <summary>Whether a sheet is being turned.</summary>
    public bool IsTurning => _turning is not null;

    /// <summary>Whether the roll passes in front of the wire now; before it the sheet lies under the wire, and after it behind.</summary>
    internal bool HidesTheWire
    {
        get
        {
            (double edge, double roll) = At(Progress);
            return IsTurning && edge - roll < WireShare && edge > 0.02;
        }
    }

    /// <summary>How far the sheet is.</summary>
    internal double Progress => (double)GetValue(ProgressProperty);

    /// <summary>Turns from one sheet to the other.</summary>
    /// <param name="from">The sheet that was on top.</param>
    /// <param name="to">The sheet that will be.</param>
    /// <param name="forward">Whether the old one goes up; otherwise the new one comes down over it.</param>
    public void Turn(ImageSource from, ImageSource to, bool forward)
    {
        (_turning, _staying) = forward ? (from, to) : (to, from);
        var turn = new DoubleAnimation(forward ? 0 : 1, forward ? 1 : 0, TurnTime);
        ImageSource mine = _turning;
        turn.Completed += (_, _) =>
        {
            if (ReferenceEquals(mine, _turning))
            {
                Stop();
            }
        };
        turn.Freeze();
        BeginAnimation(ProgressProperty, turn);
    }

    /// <summary>Takes the sheet away at once.</summary>
    public void Stop()
    {
        if (!IsTurning)
        {
            return;
        }

        _turning = _staying = null;
        BeginAnimation(ProgressProperty, null);
        InvalidateVisual();
        Finished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Puts a turn at one instant, without moving.</summary>
    internal void Pose(ImageSource turning, ImageSource staying, double progress)
    {
        (_turning, _staying) = (turning, staying);
        BeginAnimation(ProgressProperty, null);
        SetCurrentValue(ProgressProperty, progress);
        InvalidateVisual();
    }

    /// <summary>The lower edge and the height of the roll at one instant, in heights of the sheet.</summary>
    internal static (double Edge, double Roll) At(double progress) => (Along(Edges, progress), Along(Rolls, progress));

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_turning is null || _staying is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        double width = ActualWidth;
        double height = ActualHeight;
        double t = Math.Clamp(Progress, 0, 1);
        (double edgeShare, double rollShare) = At(t);
        double edge = edgeShare * height;
        double roll = rollShare * height;
        double lean = 0.036 * height * Math.Sin(Math.PI * t);
        double wide = 0.022 * width * Math.Sin(Math.PI * Math.Min(1, t * 1.1));
        var sheet = new Rect(0, 0, width, height);

        drawingContext.DrawImage(_staying, sheet);

        // What still lies flat of the sheet being turned.
        if (edge > 0)
        {
            drawingContext.PushClip(Strip(0, width, -lean, edge, lean, 0));
            drawingContext.DrawImage(_turning, sheet);
            if (roll > 1)
            {
                drawingContext.DrawGeometry(ShadowAbove, null, Strip(0, width, edge - roll - (0.05 * height), edge - roll, lean, lean));
            }

            drawingContext.Pop();

            drawingContext.PushClip(new RectangleGeometry(sheet, 14, 14));
            drawingContext.DrawGeometry(ShadowBelow, null, Strip(0, width, edge, edge + (0.15 * height * Math.Min(1, (roll / height * 5) + 0.2)), lean, lean));
            drawingContext.Pop();
        }

        if (roll > 0.5)
        {
            // The pen of the same color rounds the corners of the roll.
            const double Round = 5;
            double inside = Math.Min(Round / 2, roll / 2);
            drawingContext.DrawGeometry(
                Back,
                new Pen(Back, inside * 2) { LineJoin = PenLineJoin.Round },
                Strip(-wide + inside, width + wide - inside, edge - roll + inside, edge - inside, lean, lean));
        }
    }

    // A band across the sheet whose left end hangs lower than its right one.
    private static Geometry Strip(double left, double right, double top, double bottom, double leanBottom, double leanTop)
    {
        var strip = new StreamGeometry();
        using (StreamGeometryContext context = strip.Open())
        {
            context.BeginFigure(new Point(left, top + leanTop), true, true);
            context.PolyLineTo([new Point(right, top - leanTop), new Point(right, bottom - leanBottom), new Point(left, bottom + leanBottom)], true, true);
        }

        strip.Freeze();
        return strip;
    }

    private static double Along(double[] values, double t)
    {
        if (t <= 0)
        {
            return values[0];
        }

        for (int i = 1; i < Times.Length; i++)
        {
            if (t <= Times[i])
            {
                // Catmull-Rom between the two instants, so that the speed never jumps.
                double x = (t - Times[i - 1]) / (Times[i] - Times[i - 1]);
                double before = values[Math.Max(0, i - 2)];
                double after = values[Math.Min(values.Length - 1, i + 1)];
                double a = values[i - 1];
                double b = values[i];
                return 0.5 * ((2 * a) + ((b - before) * x) + (((2 * before) - (5 * a) + (4 * b) - after) * x * x) + (((3 * a) - before - (3 * b) + after) * x * x * x));
            }
        }

        return values[^1];
    }

    private static Brush Fade(byte alpha, Point from, Point to) =>
        Frozen(new LinearGradientBrush(Color.FromArgb(alpha, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), from, to));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}

/// <summary>The wire that binds the sheets: a row of rings over the top edge, half of each above it.</summary>
public sealed class WireRings : FrameworkElement
{
    private const int Count = 11;
    private const double RingWidth = 5;
    private const double RingHeight = 21;

    private static readonly Brush Steel = Make();
    private static readonly Brush Hole = Solid(Color.FromRgb(0x3A, 0x3D, 0x45));
    private static readonly Brush HoleEdge = Solid(Color.FromRgb(0xDD, 0xDF, 0xE3));

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(0, RingHeight);

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double step = ActualWidth / Count;
        for (int i = 0; i < Count; i++)
        {
            double x = (i + 0.5) * step;
            drawingContext.DrawEllipse(HoleEdge, null, new Point(x, RingHeight - 3), 4.6, 4.6);
            drawingContext.DrawEllipse(Hole, null, new Point(x, RingHeight - 3), 3.4, 3.4);
            drawingContext.DrawRoundedRectangle(Steel, null, new Rect(x - (RingWidth / 2), 0, RingWidth, RingHeight - 2), RingWidth / 2, RingWidth / 2);
        }
    }

    private static Brush Make()
    {
        var steel = new LinearGradientBrush(
            [
                new GradientStop(Color.FromRgb(0x7C, 0x80, 0x88), 0),
                new GradientStop(Color.FromRgb(0xF4, 0xF5, 0xF7), 0.38),
                new GradientStop(Color.FromRgb(0xB4, 0xB7, 0xBE), 0.68),
                new GradientStop(Color.FromRgb(0x62, 0x66, 0x6E), 1),
            ],
            new Point(0, 0), new Point(1, 0));
        steel.Freeze();
        return steel;
    }

    private static Brush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
