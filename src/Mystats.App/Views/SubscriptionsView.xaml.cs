using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Mystats.App.Controls;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>The desk calendar of the subscriptions and the list beside it. The sheet turns when the month changes.</summary>
public partial class SubscriptionsView : UserControl
{
    private const double RoomForBoth = 720;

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

    // The list goes beside the calendar or, in a narrow window, under it.
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool beside = e.NewSize.Width >= RoomForBoth;
        Grid.SetColumn(List, beside ? 1 : 0);
        Grid.SetRow(List, beside ? 0 : 1);
        Grid.SetColumnSpan(List, beside ? 1 : 2);
        List.Margin = beside ? new Thickness(28, 6, 0, 0) : new Thickness(0, 26, 0, 0);
    }
}
