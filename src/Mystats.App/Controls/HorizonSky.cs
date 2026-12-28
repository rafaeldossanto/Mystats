using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Mystats.App.Controls;

/// <summary>
/// The sky behind a page: the light of the open area rising behind a horizon, and the dark ground where the content lies. The
/// line sits under the element the page marked (<see cref="Horizon.IsLineProperty"/>) and goes up as the page scrolls. A new
/// light fades in over the one before. It also knows when the page's big number is out of sight, for the header to repeat it.
/// </summary>
public sealed class HorizonSky : Grid
{
    private const double RestingLine = 210;
    private static readonly Duration Change = new(TimeSpan.FromMilliseconds(600));

    /// <summary>The area whose light shines (<see cref="AreaLook.KeyOf"/>).</summary>
    public static readonly DependencyProperty AreaProperty = DependencyProperty.Register(
        nameof(Area), typeof(string), typeof(HorizonSky), new PropertyMetadata("Overview", (d, _) => ((HorizonSky)d).Light()));

    /// <summary>Whether the light fades towards the left, where the side menu is.</summary>
    public static readonly DependencyProperty FadesLeftProperty = DependencyProperty.Register(
        nameof(FadesLeft), typeof(bool), typeof(HorizonSky), new PropertyMetadata(true, (d, _) => ((HorizonSky)d).Light()));

    private static readonly DependencyPropertyKey NumberKey = DependencyProperty.RegisterReadOnly(
        nameof(Number), typeof(TextBlock), typeof(HorizonSky), new PropertyMetadata(null));

    private static readonly DependencyPropertyKey IsNumberAwayKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNumberAway), typeof(bool), typeof(HorizonSky), new PropertyMetadata(false));

    /// <summary>The big number of the page.</summary>
    public static readonly DependencyProperty NumberProperty = NumberKey.DependencyProperty;

    /// <summary>Whether the big number scrolled out of the page.</summary>
    public static readonly DependencyProperty IsNumberAwayProperty = IsNumberAwayKey.DependencyProperty;

    private readonly Grid _scenes = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly TranslateTransform _rise = new();
    private readonly List<FrameworkElement> _marks = [];

    /// <summary>Creates the sky.</summary>
    public HorizonSky()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        _scenes.RenderTransform = _rise;
        _scenes.Height = RestingLine + SkyScene.Ground;
        Children.Add(_scenes);
        Light();
        Loaded += (_, _) =>
        {
            LayoutUpdated -= OnLayoutUpdated;
            LayoutUpdated += OnLayoutUpdated;
        };
        Unloaded += (_, _) => LayoutUpdated -= OnLayoutUpdated;
    }

    /// <summary>The area whose light shines.</summary>
    public string Area
    {
        get => (string)GetValue(AreaProperty);
        set => SetValue(AreaProperty, value);
    }

    /// <summary>Whether the light fades towards the left.</summary>
    public bool FadesLeft
    {
        get => (bool)GetValue(FadesLeftProperty);
        set => SetValue(FadesLeftProperty, value);
    }

    /// <summary>The big number of the page.</summary>
    public TextBlock? Number => (TextBlock?)GetValue(NumberProperty);

    /// <summary>Whether the big number scrolled out of the page.</summary>
    public bool IsNumberAway => (bool)GetValue(IsNumberAwayProperty);

    /// <summary>Follows an element the page marked, until it leaves the screen for good.</summary>
    internal void Follow(FrameworkElement mark)
    {
        if (_marks.Contains(mark))
        {
            return;
        }

        _marks.Add(mark);
        mark.Unloaded += OnMarkUnloaded;
        Look();
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size arrangeSize)
    {
        // The light may be taller than the window and scrolls with the page: arranged in the window's size, it would be cut there.
        _scenes.Arrange(new Rect(0, 0, arrangeSize.Width, Math.Max(arrangeSize.Height, _scenes.Height)));
        return arrangeSize;
    }

    private void OnMarkUnloaded(object sender, RoutedEventArgs e)
    {
        var mark = (FrameworkElement)sender;
        mark.Unloaded -= OnMarkUnloaded;
        _marks.Remove(mark);
    }

    // Every scroll and every resize ends in a layout pass, so this alone keeps the line under its element.
    private void OnLayoutUpdated(object? sender, EventArgs e) => Look();

    private void Look()
    {
        (double line, double scrolled) = Line();
        double height = Math.Max(1, line) + SkyScene.Ground;
        if (Math.Abs(_scenes.Height - height) > 0.5)
        {
            _scenes.Height = height;
        }

        _rise.Y = -scrolled;

        var number = _marks.LastOrDefault(m => m is TextBlock && m.IsVisible) as TextBlock;
        SetValue(NumberKey, number);
        SetValue(IsNumberAwayKey, number is not null && IsAbovePage(number));
    }

    private (double Line, double Scrolled) Line()
    {
        FrameworkElement? mark = _marks.LastOrDefault(m => Horizon.GetIsLine(m) && m.IsVisible);
        if (mark is null || PresentationSource.FromVisual(this) is null || PresentationSource.FromVisual(mark) is null)
        {
            return (RestingLine, 0);
        }

        double scrolled = PageOf(mark)?.VerticalOffset ?? 0;
        return (mark.TransformToVisual(this).Transform(new Point(0, mark.ActualHeight)).Y + scrolled, scrolled);
    }

    private static bool IsAbovePage(TextBlock number) =>
        PageOf(number) is { } page && number.TransformToAncestor(page).Transform(new Point(0, number.ActualHeight)).Y < 0;

    private static ScrollViewer? PageOf(DependencyObject element)
    {
        for (DependencyObject? at = VisualTreeHelper.GetParent(element); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ScrollViewer page)
            {
                return page;
            }
        }

        return null;
    }

    private void Light()
    {
        var scene = new SkyScene(AreaLook.ColorsOf(Area), this);
        if (_scenes.Children.Count == 0 || !IsLoaded || !Glide.Animates)
        {
            _scenes.Children.Clear();
            _scenes.Children.Add(scene);
            return;
        }

        scene.Opacity = 0;
        _scenes.Children.Add(scene);
        var appear = new DoubleAnimation(1, Change) { EasingFunction = BezierEase.Of(0.22, 1, 0.36, 1) };
        appear.Completed += (_, _) =>
        {
            // The lights under this one no longer show.
            int at = _scenes.Children.IndexOf(scene);
            if (at > 0)
            {
                _scenes.Children.RemoveRange(0, at);
            }
        };
        scene.BeginAnimation(OpacityProperty, appear);
    }

    /// <summary>One light, painted once per size: three glows on the line, a fine grain so the dark gradient shows no bands, and the ground.</summary>
    private sealed class SkyScene(AreaColors colors, HorizonSky sky) : FrameworkElement
    {
        /// <summary>The room under the line, for the ground to curve down to the edges.</summary>
        public const double Ground = 260;

        private const double GroundHeight = 550;
        private const double FadeFrom = 20;
        private const double FadeTo = 260;
        private static readonly Brush Grain = PaintGrain();

        /// <inheritdoc />
        protected override void OnRender(DrawingContext drawingContext)
        {
            double width = ActualWidth;
            double line = ActualHeight - Ground;
            if (width <= 0 || line <= 0)
            {
                return;
            }

            var night = (SolidColorBrush)Brushes.Get("BgBrush");
            var all = new Rect(0, 0, width, ActualHeight);
            var above = new Rect(0, 0, width, line + 90);
            var middle = new Point(width / 2, line);
            Color white = Colors.White;
            drawingContext.DrawRectangle(night, null, all);
            drawingContext.DrawRectangle(Glow(middle, width * 1.2, line * 1.02, colors.Deep, 0xD9), null, above);
            drawingContext.DrawRectangle(Glow(middle, width * 0.78, 210, colors.Sky, 0xFF), null, above);
            drawingContext.DrawRectangle(Glow(middle, width * 0.34, 90, AreaGradientConverter.Blend(white, colors.Sky, 0x73), 0xFF), null, above);
            drawingContext.DrawRectangle(Grain, null, above);

            // The edge of the ground: a line 2 px thick at the top that thins out to the sides.
            var edge = new SolidColorBrush(AreaGradientConverter.Blend(white, colors.Sky, 0x66));
            edge.Freeze();
            drawingContext.DrawEllipse(edge, null, new Point(middle.X, line - 2 + GroundHeight), width, GroundHeight);
            drawingContext.DrawEllipse(night, null, new Point(middle.X, line + GroundHeight), width, GroundHeight);

            if (sky.FadesLeft)
            {
                Color dark = night.Color;
                var fade = new LinearGradientBrush(dark, Color.FromArgb(0, dark.R, dark.G, dark.B), new Point(FadeFrom, 0), new Point(FadeTo, 0))
                {
                    MappingMode = BrushMappingMode.Absolute,
                };
                fade.Freeze();
                drawingContext.DrawRectangle(fade, null, new Rect(0, 0, Math.Min(width, FadeTo), ActualHeight));
            }
        }

        private static RadialGradientBrush Glow(Point center, double across, double up, Color color, byte alpha)
        {
            var brush = new RadialGradientBrush(Color.FromArgb(alpha, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B))
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = center,
                GradientOrigin = center,
                RadiusX = across,
                RadiusY = up,
            };
            brush.Freeze();
            return brush;
        }

        // Light and dark specks at 1% to 4%, on a tile made at run time (the repository holds no picture).
        private static ImageBrush PaintGrain()
        {
            const int side = 200;
            var random = new Random(7);
            byte[] pixels = new byte[side * side * 4];
            for (int at = 0; at < pixels.Length; at += 4)
            {
                double tone = random.NextDouble() + random.NextDouble() - 1;
                pixels[at] = pixels[at + 1] = pixels[at + 2] = tone > 0 ? (byte)255 : (byte)0;
                pixels[at + 3] = (byte)(Math.Abs(tone) * 14);
            }

            BitmapSource picture = BitmapSource.Create(side, side, 96, 96, PixelFormats.Bgra32, null, pixels, side * 4);
            picture.Freeze();
            var brush = new ImageBrush(picture) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, side, side) };
            brush.Freeze();
            return brush;
        }
    }
}
