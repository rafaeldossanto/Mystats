using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Mystats.App.Controls;

/// <summary>
/// A row of cards with the picked one in the middle: a click or an arrow key brings a card to the middle, and a click on the
/// one already there (or Enter) opens it. The row fades out at both ends.
/// </summary>
public sealed class CardDeck : ListBox
{
    /// <summary>What a click on the card in the middle runs, with its item.</summary>
    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(CardDeck), new PropertyMetadata(null));

    private ListBoxItem? _pressed;

    /// <summary>What a click on the card in the middle runs, with its item.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <inheritdoc />
    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        ArgumentNullException.ThrowIfNull(sizeInfo);
        base.OnRenderSizeChanged(sizeInfo);
        double width = sizeInfo.NewSize.Width;
        var ends = new LinearGradientBrush(
            [new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.13), new GradientStop(Colors.Black, 0.87), new GradientStop(Colors.Transparent, 1)],
            new Point(0, 0),
            new Point(Math.Max(1, width), 0))
        {
            MappingMode = BrushMappingMode.Absolute,
        };
        ends.Freeze();
        OpacityMask = ends;
    }

    // The list would pick a card when the button goes down and then every card that slides under the mouse while it is held.
    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        _pressed = CardAt(e.OriginalSource);
        _pressed?.Focus();
        e.Handled = _pressed is not null;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_pressed is { } card && CardAt(e.OriginalSource) == card)
        {
            if (card.IsSelected)
            {
                Open();
            }
            else
            {
                SelectedItem = ItemContainerGenerator.ItemFromContainer(card);
            }

            e.Handled = true;
        }

        _pressed = null;
        base.OnPreviewMouseLeftButtonUp(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        int? target = e.Key switch
        {
            Key.Left => SelectedIndex - 1,
            Key.Right => SelectedIndex + 1,
            Key.Home => 0,
            Key.End => Items.Count - 1,
            _ => null,
        };
        if (target is { } index)
        {
            SelectedIndex = Math.Clamp(index, 0, Items.Count - 1);
            (ItemContainerGenerator.ContainerFromIndex(SelectedIndex) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space)
        {
            Open();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void Open()
    {
        if (SelectedItem is { } item && OpenCommand?.CanExecute(item) == true)
        {
            OpenCommand.Execute(item);
        }
    }

    private ListBoxItem? CardAt(object source) =>
        source is DependencyObject element ? ContainerFromElement(this, element) as ListBoxItem : null;
}

/// <summary>Lays the cards of a <see cref="CardDeck"/> side by side around the middle; the others are smaller and dimmer than the picked one.</summary>
public sealed class DeckPanel : Panel
{
    private const double Smaller = 0.88;
    private const double Dimmer = 0.82;
    private static readonly Duration Slide = new(TimeSpan.FromMilliseconds(400));

    /// <summary>The index of the card in the middle.</summary>
    public static readonly DependencyProperty PickedProperty = DependencyProperty.Register(
        nameof(Picked), typeof(int), typeof(DeckPanel), new PropertyMetadata(0, (d, e) => ((DeckPanel)d).MoveTo((int)e.NewValue)));

    /// <summary>The room between two cards.</summary>
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(DeckPanel), new FrameworkPropertyMetadata(14d, FrameworkPropertyMetadataOptions.AffectsArrange));

    // Where the row is: it goes from one index to the next while the cards slide.
    private static readonly DependencyProperty PlaceProperty = DependencyProperty.Register(
        "Place", typeof(double), typeof(DeckPanel), new PropertyMetadata(0d, (d, _) => ((DeckPanel)d).Spread()));

    /// <summary>The index of the card in the middle.</summary>
    public int Picked
    {
        get => (int)GetValue(PickedProperty);
        set => SetValue(PickedProperty, value);
    }

    /// <summary>The room between two cards.</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    /// <summary>The size and the opacity of a card this many places away from the middle.</summary>
    internal static (double Scale, double Opacity) Look(double away)
    {
        double share = Math.Min(1, Math.Abs(away));
        return (1 - ((1 - Smaller) * share), 1 - ((1 - Dimmer) * share));
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        double height = 0;
        double width = 0;
        foreach (UIElement card in InternalChildren)
        {
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            height = Math.Max(height, card.DesiredSize.Height);
            width = Math.Max(width, card.DesiredSize.Width);
        }

        return new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : width, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (UIElement card in InternalChildren)
        {
            Size size = card.DesiredSize;
            card.Arrange(new Rect((finalSize.Width - size.Width) / 2, (finalSize.Height - size.Height) / 2, size.Width, size.Height));
        }

        Spread();
        return finalSize;
    }

    private void MoveTo(int index)
    {
        if (!IsLoaded || !Glide.Animates || index < 0)
        {
            BeginAnimation(PlaceProperty, null);
            SetValue(PlaceProperty, (double)Math.Max(0, index));
            return;
        }

        var slide = new DoubleAnimation(index, Slide) { EasingFunction = BezierEase.Of(0.22, 1, 0.36, 1) };
        slide.Freeze();
        BeginAnimation(PlaceProperty, slide);
    }

    private void Spread()
    {
        double place = (double)GetValue(PlaceProperty);
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            UIElement card = InternalChildren[i];
            double away = i - place;
            (double scale, double opacity) = Look(away);
            card.Opacity = opacity;
            card.RenderTransformOrigin = new Point(0.5, 0.5);
            card.RenderTransform = new MatrixTransform(scale, 0, 0, scale, away * (card.DesiredSize.Width + Gap), 0);
            SetZIndex(card, Math.Abs(away) < 0.5 ? 1 : 0);
        }
    }
}
