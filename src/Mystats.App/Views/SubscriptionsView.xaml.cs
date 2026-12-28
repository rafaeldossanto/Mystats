using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mystats.App.Controls;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>
/// The desk calendar of the subscriptions and the list beside it. The sheet turns when the month changes. On a page of its own,
/// which gives it something to show beside the list (<see cref="Aside"/>), the calendar stands in the middle, in front of the
/// horizon, and both go under it.
/// </summary>
public partial class SubscriptionsView : UserControl
{
    private const double RoomForBoth = 720;
    private const double Gap = 34;

    /// <summary>What goes beside the list on a page of its own, or <c>null</c>.</summary>
    public static readonly DependencyProperty AsideProperty = DependencyProperty.Register(
        nameof(Aside), typeof(object), typeof(SubscriptionsView), new PropertyMetadata(null, (d, _) => ((SubscriptionsView)d).Arrange()));

    private SubscriptionsViewModel? _model;

    /// <summary>Creates the view.</summary>
    public SubscriptionsView()
    {
        InitializeComponent();
        Paper.DataContext = null;
        Curl.ProgressChanged += (_, _) => Panel.SetZIndex(Rings, Curl.HidesTheWire ? 0 : 2);
        Curl.Finished += (_, _) => Panel.SetZIndex(Rings, 2);
        Panel.SetZIndex(Curl, 1);
        Panel.SetZIndex(Rings, 2);
        DataContextChanged += (_, e) => Follow(e.NewValue as SubscriptionsViewModel);
        IsVisibleChanged += (_, _) => Curl.Stop();
    }

    /// <summary>What goes beside the list on a page of its own.</summary>
    public object? Aside
    {
        get => GetValue(AsideProperty);
        set => SetValue(AsideProperty, value);
    }

    private void Follow(SubscriptionsViewModel? model)
    {
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = model;
        Paper.DataContext = model?.Sheet;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubscriptionsViewModel.Sheet))
        {
            Show(_model?.Sheet);
        }
    }

    private void Show(SubscriptionSheet? sheet)
    {
        Curl.Stop();
        var old = Paper.DataContext as SubscriptionSheet;
        if (old is null || sheet is null || old.Month == sheet.Month || !IsLoaded || !IsVisible || !Glide.Animates)
        {
            Paper.DataContext = sheet;
            return;
        }

        ImageSource from = Picture();
        Paper.DataContext = sheet;
        Paper.UpdateLayout();
        Curl.Turn(from, Picture(), sheet.Month > old.Month);
    }

    /// <summary>The sheet as it is now, as sharp as the screen (its scale and the zoom of the window).</summary>
    internal ImageSource Picture()
    {
        double scale = VisualTreeHelper.GetDpi(Paper).DpiScaleX;
        if (Window.GetWindow(this) is { } window)
        {
            scale *= Math.Max(1, Paper.TransformToAncestor(window).TransformBounds(new Rect(0, 0, 1, 1)).Width);
        }

        var size = new Rect(0, 0, Paper.ActualWidth, Paper.ActualHeight);
        var drawing = new DrawingVisual();
        using (DrawingContext context = drawing.RenderOpen())
        {
            context.DrawRectangle(new VisualBrush(Paper) { Viewbox = size, ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill }, null, size);
        }

        var picture = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(drawing);
        picture.Freeze();
        return picture;
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Arrange();

    // The list goes beside the calendar or, in a narrow window, under it. On its own page the calendar has the line to itself,
    // and what is beside the list goes under it when there is no room.
    private void Arrange()
    {
        bool isPage = Aside is not null;
        bool both = ActualWidth >= RoomForBoth;
        First.Width = isPage && both ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        Figure.Visibility = isPage ? Visibility.Collapsed : Visibility.Visible; // the page has it as its big number
        Horizon.SetIsLine(Line, isPage);
        Desk.HorizontalAlignment = isPage ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        Grid.SetColumnSpan(Desk, isPage ? 2 : 1);

        bool beside = both && !isPage;
        Grid.SetColumn(List, beside ? 1 : 0);
        Grid.SetRow(List, beside ? 0 : 1);
        Grid.SetColumnSpan(List, both ? 1 : 2);
        List.Margin = beside ? new Thickness(28, 6, 0, 0) : new Thickness(0, isPage ? 40 : 26, isPage && both ? Gap / 2 : 0, 0);

        Grid.SetColumn(Beside, both ? 1 : 0);
        Grid.SetRow(Beside, both ? 1 : 2);
        Grid.SetColumnSpan(Beside, both ? 1 : 2);
        Beside.Margin = both ? new Thickness(Gap / 2, 40, 0, 0) : new Thickness(0, 34, 0, 0);
    }
}
