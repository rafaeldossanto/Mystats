using System.Windows;
using System.Windows.Media;
using Mystats.App.ViewModels;

namespace Mystats.App.Controls;

/// <summary>
/// The small mark of a state: a circle when all is well, a diamond for what needs attention and a square for what failed, so the
/// state does not depend on telling the colours apart.
/// </summary>
public sealed class StateMark : FrameworkElement
{
    private const double Side = 8;

    /// <summary>The state: an <see cref="AreaStatusKind"/>, a <see cref="SiteState"/> or a <see cref="Tone"/>.</summary>
    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(object), typeof(StateMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether it shows only when something is wrong, as on the corner of an icon.</summary>
    public static readonly DependencyProperty OnlyTroubleProperty = DependencyProperty.Register(
        nameof(OnlyTrouble), typeof(bool), typeof(StateMark), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>8 px is the default size, not a local value: a size set by a template must win over it.</summary>
    static StateMark()
    {
        WidthProperty.OverrideMetadata(typeof(StateMark), new FrameworkPropertyMetadata(Side));
        HeightProperty.OverrideMetadata(typeof(StateMark), new FrameworkPropertyMetadata(Side));
    }

    /// <summary>The state.</summary>
    public object? State
    {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    /// <summary>Whether it shows only when something is wrong.</summary>
    public bool OnlyTrouble
    {
        get => (bool)GetValue(OnlyTroubleProperty);
        set => SetValue(OnlyTroubleProperty, value);
    }

    /// <summary>The brush of a state, and how far it is from good: 0 is a circle, 1 a diamond and 2 a square.</summary>
    internal static (string Brush, int Trouble) LookOf(object? state) => state switch
    {
        AreaStatusKind.Ok or SiteState.Up or Tone.Good => ("GoodBrush", 0),
        AreaStatusKind.Running or AreaStatusKind.Demo or Tone.Accent => ("AccentBrush", 0),
        AreaStatusKind.NotConfigured or Tone.Warning => ("WarnMarkBrush", 1),
        AreaStatusKind.Error or SiteState.Down or Tone.Bad => ("BadBrush", 2),
        _ => ("MutedBrush", 0),
    };

    /// <inheritdoc />
    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        (string key, int trouble) = LookOf(State);
        if (OnlyTrouble && trouble == 0)
        {
            return;
        }

        Brush brush = Brushes.Get(key);
        double side = Math.Min(ActualWidth, ActualHeight);
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        var square = new Rect(middle.X - (side / 2), middle.Y - (side / 2), side, side);
        switch (trouble)
        {
            case 0:
                drawingContext.DrawEllipse(brush, null, middle, side / 2, side / 2);
                break;
            case 1:
                drawingContext.PushTransform(new RotateTransform(45, middle.X, middle.Y));
                drawingContext.DrawRoundedRectangle(brush, null, square, 1.5, 1.5);
                drawingContext.Pop();
                break;
            default:
                drawingContext.DrawRoundedRectangle(brush, null, square, 1.5, 1.5);
                break;
        }
    }
}
