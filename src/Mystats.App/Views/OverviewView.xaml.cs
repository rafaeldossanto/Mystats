using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>The overview page.</summary>
public partial class OverviewView : UserControl
{
    private const double CalendarWidth = 850;
    private const double HighlightsWidth = 300;

    /// <summary>Creates the page.</summary>
    public OverviewView() => InitializeComponent();

    /// <summary>
    /// The highlights of the activity calendar: under it in one line, or beside it in two when the card has room for both.
    /// </summary>
    private void OnActivitySizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool beside = e.NewSize.Width >= CalendarWidth + HighlightsWidth;
        Grid.SetRow(Highlights, beside ? 0 : 1);
        Grid.SetColumn(Highlights, beside ? 1 : 0);
        Grid.SetColumnSpan(Highlights, beside ? 1 : 2);
        Highlights.Margin = beside ? new Thickness(22, 0, -8, -8) : new Thickness(0, 14, -8, -8);
        Highlights.Tag = beside ? 2 : 6;
    }

    private void OnCardClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AreaViewModel or StripTile } element && DataContext is OverviewViewModel overview)
        {
            overview.OpenCommand.Execute(element.DataContext);
        }
    }
}
