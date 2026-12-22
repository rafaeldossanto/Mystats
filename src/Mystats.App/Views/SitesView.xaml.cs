using System.Windows;
using System.Windows.Controls;
using Mystats.App.Controls;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>The Sites page.</summary>
public partial class SitesView : UserControl
{
    /// <summary>Creates the page.</summary>
    public SitesView() => InitializeComponent();

    /// <summary>Turns the globe beside the list to the country that was clicked.</summary>
    private void OnCountryClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GlobeView globe, DataContext: CountryRank { Point: { } point } })
        {
            globe.TurnTo(point);
        }
    }
}
