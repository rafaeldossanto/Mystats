using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Mystats.App.Controls;

/// <summary>A place on the globe, in degrees north and east.</summary>
public readonly record struct GlobePlace(double Latitude, double Longitude);

/// <summary>A point lit on the globe.</summary>
/// <param name="Place">Where it is.</param>
/// <param name="Name">What the label calls it.</param>
/// <param name="ValueText">The figure of the label.</param>
/// <param name="Share">Its figure against the largest one, 0 to 1: the area of the point.</param>
public sealed record GlobePoint(GlobePlace Place, string Name, string ValueText, double Share);

/// <summary>
/// The Earth seen from space, turning slowly, with a point on each country that has traffic: the more traffic, the larger the
/// point. The land is made of dots. Dragging turns it, the mouse over it stops it and shows the label of the point under it, and
/// <see cref="TurnTo"/> brings a place to the front. It only works while on screen, and stands still, with the largest point in
/// front, when Windows is set to show no animations.
/// </summary>
public sealed class GlobeView : FrameworkElement
{
    private const double DegreesPerSecond = 7;
    private const double Tilt = 14;
    private const double MaxTilt = 60;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(33);
    private static readonly TimeSpan TurnTime = TimeSpan.FromSeconds(0.9);
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(5);

    /// <summary>The points, the largest first.</summary>
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<GlobePoint>), typeof(GlobeView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((GlobeView)d).OnPointsChanged()));

    /// <summary>The color of the points.</summary>
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Color), typeof(GlobeView),
        new FrameworkPropertyMetadata(Color.FromRgb(0x38, 0xB6, 0xF0), FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly DispatcherTimer _timer;
    private WriteableBitmap? _land;
    private byte[] _pixels = [];
    private long _lastFrame;
    private double _pulse;

    // The point of the Earth in front, and what moves it.
    private GlobePlace _front = new(Tilt, -40);
    private bool _placed;
    private (GlobePlace From, GlobePlace To, double Done)? _turn;
    private double _rest;
    private Point? _drag;
    private Point? _mouse;
    private GlobePoint? _shown;

    /// <summary>Creates the globe.</summary>
    public GlobeView()
    {
        // Below everything else: a busy window drops frames of the globe, never clicks or updates.
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = Frame };
        _timer.Tick += (_, _) => OnFrame();
        Loaded += (_, _) => StartOrStop();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => StartOrStop();
        Cursor = Cursors.SizeAll;
    }

    /// <summary>The points, the largest first.</summary>
    public IReadOnlyList<GlobePoint>? Points
    {
        get => (IReadOnlyList<GlobePoint>?)GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    /// <summary>The color of the points.</summary>
    public Color Stroke
    {
        get => (Color)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    private static bool Animates => SystemParameters.ClientAreaAnimation;

    /// <summary>Turns the globe until the place is in front, shows its label and rests there for a while.</summary>
    public void TurnTo(GlobePoint point)
    {
        ArgumentNullException.ThrowIfNull(point);
        var to = new GlobePlace(Math.Clamp(point.Place.Latitude, -MaxTilt, MaxTilt), point.Place.Longitude);
        _shown = point;
        _rest = Rest.TotalSeconds;
        if (Animates)
        {
            _turn = (_front, to, 0);
        }
        else
        {
            _front = to;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Where a place falls on a globe of radius 1 with <paramref name="front"/> in the middle: right, up and towards the viewer.
    /// A depth below zero is on the far side.
    /// </summary>
    internal static (double X, double Y, double Depth) Project(GlobePlace place, GlobePlace front)
    {
        double latitude = place.Latitude * Math.PI / 180;
        double tilt = front.Latitude * Math.PI / 180;
        double turn = (place.Longitude - front.Longitude) * Math.PI / 180;
        double cos = Math.Cos(latitude) * Math.Cos(turn);
        return (
            Math.Cos(latitude) * Math.Sin(turn),
            (Math.Cos(tilt) * Math.Sin(latitude)) - (Math.Sin(tilt) * cos),
            (Math.Sin(tilt) * Math.Sin(latitude)) + (Math.Cos(tilt) * cos));
    }

    /// <summary>The way from one place to another, <paramref name="done"/> of it (0 to 1), by the shorter side of the Earth.</summary>
    internal static GlobePlace Between(GlobePlace from, GlobePlace to, double done)
    {
        double eased = done < 0.5 ? 4 * done * done * done : 1 - (Math.Pow((-2 * done) + 2, 3) / 2);
        return new GlobePlace(
            from.Latitude + ((to.Latitude - from.Latitude) * eased),
            Wrap(from.Longitude + (Wrap(to.Longitude - from.Longitude) * eased)));
    }

    /// <summary>A longitude from -180 up to 180.</summary>
    internal static double Wrap(double longitude) => longitude - (360 * Math.Floor((longitude + 180) / 360));

    /// <summary>The radius of a point: its area follows its share, and the smallest is still seen.</summary>
    internal static double PointRadius(double share) => 1.8 + (5.2 * Math.Sqrt(Math.Clamp(share, 0, 1)));

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point at = e.GetPosition(this);
        if (_drag is { } from && Radius > 0)
        {
            double degrees = 180 / Math.PI / Radius;
            _front = new GlobePlace(
                Math.Clamp(_front.Latitude + ((at.Y - from.Y) * degrees), -MaxTilt, MaxTilt),
                Wrap(_front.Longitude - ((at.X - from.X) * degrees)));
            _drag = at;
        }

        _mouse = at;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _drag = e.GetPosition(this);
        _turn = null;
        _shown = null;
        CaptureMouse();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _drag = null;
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _mouse = null;
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double radius = Radius;
        if (radius < 20)
        {
            return;
        }

        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        DrawSphere(drawingContext, middle, radius);
        DrawLand(drawingContext, middle, radius);
        DrawPoints(drawingContext, middle, radius);
    }

    // Room around the globe for the glow of its edge.
    private double Radius => (Math.Min(ActualWidth, ActualHeight) / 2) - 8;

    private void OnPointsChanged()
    {
        _shown = null;
        if (!_placed && Points is { Count: > 0 } points)
        {
            _placed = true;
            _front = new GlobePlace(Math.Clamp(points[0].Place.Latitude, -Tilt, Tilt), points[0].Place.Longitude);
        }
    }

    private void StartOrStop()
    {
        if (IsLoaded && IsVisible && Animates)
        {
            _lastFrame = Stopwatch.GetTimestamp();
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private void OnFrame()
    {
        // After a pause (a busy window, a minimized one) it goes on from where it was, with no jump.
        double seconds = Math.Min(0.1, Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds);
        _lastFrame = Stopwatch.GetTimestamp();
        if (Window.GetWindow(this) is { WindowState: WindowState.Minimized })
        {
            return;
        }

        Advance(seconds);
        InvalidateVisual();
    }

    /// <summary>Moves the globe by some time.</summary>
    internal void Advance(double seconds)
    {
        _pulse = (_pulse + (seconds / 2.4)) % 1;
        if (_turn is { } turn)
        {
            double done = Math.Min(1, turn.Done + (seconds / TurnTime.TotalSeconds));
            _front = Between(turn.From, turn.To, done);
            _turn = done < 1 ? turn with { Done = done } : null;
        }
        else if (_rest > 0)
        {
            _rest -= seconds;
        }
        else if (_mouse is null && _drag is null)
        {
            _shown = null;
            double level = _front.Latitude + ((Math.Clamp(_front.Latitude, -Tilt, Tilt) - _front.Latitude) * Math.Min(1, seconds));
            _front = new GlobePlace(level, Wrap(_front.Longitude + (seconds * DegreesPerSecond)));
        }
    }

    /// <summary>The place in front.</summary>
    internal GlobePlace Front => _front;

    private void DrawSphere(DrawingContext context, Point middle, double radius)
    {
        Color color = Stroke;
        var glow = new RadialGradientBrush
        {
            GradientStops =
            [
                new GradientStop(Color.FromArgb(0x00, color.R, color.G, color.B), 0.90),
                new GradientStop(Color.FromArgb(0x46, color.R, color.G, color.B), 0.945),
                new GradientStop(Color.FromArgb(0x00, color.R, color.G, color.B), 1),
            ],
        };
        glow.Freeze();
        context.DrawEllipse(glow, null, middle, radius + 8, radius + 8);

        var sea = new RadialGradientBrush(Color.FromRgb(0x1B, 0x2A, 0x45), Color.FromRgb(0x0C, 0x13, 0x21))
        {
            GradientOrigin = new Point(0.36, 0.3),
            Center = new Point(0.44, 0.4),
            RadiusX = 0.72,
            RadiusY = 0.72,
        };
        sea.Freeze();
        context.DrawEllipse(sea, null, middle, radius, radius);
    }

    /// <summary>The land, painted dot by dot on a picture with as many pixels as the screen gives it.</summary>
    private void DrawLand(DrawingContext context, Point middle, double radius)
    {
        double scale = PixelScale();
        int size = (int)Math.Ceiling(radius * 2 * scale);
        if (_land is null || _land.PixelWidth != size)
        {
            _land = new WriteableBitmap(size, size, 96, 96, PixelFormats.Pbgra32, null);
            _pixels = new byte[size * size * 4];
        }

        PaintLand(_pixels, size, _front, 1.15 * scale, (Color)FindResource("LandColor"));
        _land.WritePixels(new Int32Rect(0, 0, size, size), _pixels, size * 4, 0);
        context.DrawImage(_land, new Rect(middle.X - radius, middle.Y - radius, radius * 2, radius * 2));
    }

    /// <summary>Paints the dots on premultiplied BGRA pixels: fainter towards the edge, where they crowd.</summary>
    internal static void PaintLand(byte[] pixels, int size, GlobePlace front, double dot, Color color)
    {
        Array.Clear(pixels);
        double half = size / 2.0;
        foreach (GlobePlace place in GlobeLand.Dots)
        {
            (double x, double y, double depth) = Project(place, front);
            if (depth <= 0.02)
            {
                continue;
            }

            double strength = 0.25 + (0.6 * depth);
            double radius = dot * (0.6 + (0.4 * depth));
            double px = half + (x * half);
            double py = half - (y * half);
            int left = Math.Max(0, (int)(px - radius - 1));
            int right = Math.Min(size - 1, (int)(px + radius + 1));
            int bottom = Math.Min(size - 1, (int)(py + radius + 1));
            for (int row = Math.Max(0, (int)(py - radius - 1)); row <= bottom; row++)
            {
                for (int column = left; column <= right; column++)
                {
                    double dx = column + 0.5 - px;
                    double dy = row + 0.5 - py;
                    double cover = strength * Math.Clamp(radius + 0.5 - Math.Sqrt((dx * dx) + (dy * dy)), 0, 1);
                    int at = ((row * size) + column) * 4;
                    if (cover * 255 > pixels[at + 3])
                    {
                        pixels[at] = (byte)(color.B * cover);
                        pixels[at + 1] = (byte)(color.G * cover);
                        pixels[at + 2] = (byte)(color.R * cover);
                        pixels[at + 3] = (byte)(255 * cover);
                    }
                }
            }
        }
    }

    private void DrawPoints(DrawingContext context, Point middle, double radius)
    {
        if (Points is not { Count: > 0 } points)
        {
            return;
        }

        Color color = Stroke;
        var ring = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0x0C, 0x13, 0x21)), 1);
        ring.Freeze();
        (GlobePoint Point, Point At)? label = null;
        double nearest = 14;

        // The largest first: the small ones stay on top of them.
        for (int i = 0; i < points.Count; i++)
        {
            GlobePoint point = points[i];
            (double x, double y, double depth) = Project(point.Place, _front);
            if (depth <= 0.05)
            {
                continue;
            }

            var at = new Point(middle.X + (x * radius), middle.Y - (y * radius));
            double size = PointRadius(point.Share) * (0.65 + (0.35 * depth));
            double strength = 0.35 + (0.65 * depth);
            if (point.Share > 0.03)
            {
                context.DrawEllipse(Solid(color, 0.2 * strength), null, at, size * 2, size * 2);
            }

            if (i < 3 && Animates)
            {
                context.DrawEllipse(Solid(color, 0.28 * strength * (1 - _pulse)), null, at, size * (1 + (2.6 * _pulse)), size * (1 + (2.6 * _pulse)));
            }

            context.DrawEllipse(Solid(color, strength), ring, at, size, size);
            if (_mouse is { } mouse && _drag is null && (mouse - at).Length < Math.Max(nearest, size))
            {
                nearest = (mouse - at).Length;
                label = (point, at);
            }
            else if (label is null && ReferenceEquals(point, _shown))
            {
                label = (point, at);
            }
        }

        if (label is { } shown)
        {
            DrawLabel(context, shown.Point, shown.At);
        }
    }

    private void DrawLabel(DrawingContext context, GlobePoint point, Point at)
    {
        FormattedText name = Text(point.Name, FontWeights.Normal, "MutedBrush");
        FormattedText value = Text(point.ValueText, FontWeights.SemiBold, "TextBrush");
        double width = name.Width + value.Width + 28;
        double x = Math.Clamp(at.X - (width / 2), 0, Math.Max(0, ActualWidth - width));
        double y = at.Y - 40 < 0 ? at.Y + 14 : at.Y - 40;
        var line = new Pen(Brushes.Get("HairlineBrush"), 1);
        line.Freeze();
        context.DrawRoundedRectangle(Brushes.Get("Surface3Brush"), line, new Rect(x, y, width, 26), 8, 8);
        context.DrawText(name, new Point(x + 10, y + ((26 - name.Height) / 2)));
        context.DrawText(value, new Point(x + 18 + name.Width, y + ((26 - value.Height) / 2)));
    }

    private FormattedText Text(string text, FontWeight weight, string brush) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface((FontFamily)Application.Current.Resources["TextFont"], FontStyles.Normal, weight, FontStretches.Normal),
        12, Brushes.Get(brush), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>Pixels per unit of the layout: the screen's scale and the zoom of the window.</summary>
    private double PixelScale()
    {
        if (PresentationSource.FromVisual(this) is not { CompositionTarget: { } target, RootVisual: { } root })
        {
            return 1;
        }

        Rect unit = TransformToAncestor(root).TransformBounds(new Rect(0, 0, 1, 1));
        return Math.Clamp(unit.Width * target.TransformToDevice.M11, 0.5, 4);
    }

    private static SolidColorBrush Solid(Color color, double strength)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(255 * Math.Clamp(strength, 0, 1)), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}
