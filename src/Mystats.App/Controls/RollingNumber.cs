using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mystats.App.Controls;

/// <summary>A line of text whose digits roll to the new ones when it changes, like a counter. The rest of the text just changes.</summary>
public sealed class RollingNumber : FrameworkElement
{
    /// <summary>The text.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(RollingNumber),
        new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            (d, _) => ((RollingNumber)d).OnTextChanged()));

    /// <summary>The size of the letters.</summary>
    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(
        typeof(RollingNumber), new FrameworkPropertyMetadata(40d, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The color of the letters.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(RollingNumber));

    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(RollingNumber), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Tracking = -0.03;
    private static readonly Duration RollTime = new(TimeSpan.FromSeconds(0.9));
    private static readonly BezierEase Ease = BezierEase.Of(0.2, 0.9, 0.2, 1);

    // From the last character to the first, so the cents always meet the cents.
    private List<Slot> _slots = [];

    /// <summary>The text.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The size of the letters.</summary>
    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>The color of the letters.</summary>
    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private double Progress => (double)GetValue(ProgressProperty);

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double digit = Letter('0').WidthIncludingTrailingWhitespace;
        double width = _slots.Sum(s => Advance(s, digit));
        return new Size(Math.Max(0, width), Letter('0').Height);
    }

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        double digit = Letter('0').WidthIncludingTrailingWhitespace;
        double height = Letter('0').Height;
        double x = 0;
        drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, Math.Max(0, ActualWidth + 2), height)));
        for (int i = _slots.Count - 1; i >= 0; i--)
        {
            Slot slot = _slots[i];
            if (slot.Digit is null)
            {
                drawingContext.DrawText(Letter(slot.Symbol), new Point(x, 0));
            }
            else
            {
                double at = Math.Clamp(At(slot), 0, 9);
                int low = (int)Math.Floor(at);
                double part = at - low;
                drawingContext.DrawText(Letter((char)('0' + low)), new Point(x, -part * height));
                if (part > 0.001)
                {
                    drawingContext.DrawText(Letter((char)('1' + low)), new Point(x, (1 - part) * height));
                }
            }

            x += Advance(slot, digit);
        }

        drawingContext.Pop();
    }

    private void OnTextChanged()
    {
        string text = Text ?? string.Empty;
        var slots = new List<Slot>(text.Length);
        for (int i = text.Length - 1; i >= 0; i--)
        {
            char symbol = text[i];
            Slot? old = slots.Count < _slots.Count ? _slots[slots.Count] : null;
            slots.Add(char.IsAsciiDigit(symbol)
                ? new Slot(symbol, symbol - '0', old?.Digit is null ? 0 : At(old))
                : new Slot(symbol, null, 0));
        }

        _slots = slots;
        if (IsLoaded && IsVisible && Glide.Animates)
        {
            var roll = new DoubleAnimation(0, 1, RollTime) { EasingFunction = Ease };
            roll.Freeze();
            BeginAnimation(ProgressProperty, roll);
        }
        else
        {
            BeginAnimation(ProgressProperty, null);
        }
    }

    private double At(Slot slot) => slot.From + (((slot.Digit ?? 0) - slot.From) * Progress);

    private double Advance(Slot slot, double digit) =>
        (slot.Digit is null ? Letter(slot.Symbol).WidthIncludingTrailingWhitespace : digit) + (FontSize * Tracking);

    private FormattedText Letter(char symbol) => new(
        symbol.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal),
        FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private sealed record Slot(char Symbol, int? Digit, double From);

    // A screen reader hears the number, not the digits that pass.
    private sealed class Peer(RollingNumber owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(RollingNumber);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetNameCore() => ((RollingNumber)Owner).Text;
    }
}
