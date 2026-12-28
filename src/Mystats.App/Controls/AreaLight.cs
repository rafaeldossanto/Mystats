using System.Windows.Data;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.Controls;

/// <summary>
/// The one light of the window: the colour of the open area. The bar of the open menu item, the meters, the filled buttons and
/// the focus ring all paint with <see cref="Brush"/>, which changes by itself when <see cref="Key"/> does.
/// </summary>
public sealed partial class AreaLight : ObservableObject
{
    private AreaLight()
    {
    }

    /// <summary>The light in use.</summary>
    public static AreaLight Current { get; } = new();

    /// <summary>A brush in the light's colour (<c>AccentBrush</c> in the theme).</summary>
    public static Brush Brush { get; } = Live();

    /// <summary>The key of the open area (<see cref="AreaLook.KeyOf"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Color))]
    private string _key = "Overview";

    /// <summary>The colour of the open area.</summary>
    public Color Color => AreaLook.ColorsOf(Key).Light;

    // The binding does two jobs: it follows the colour, and it keeps the theme, which freezes what it holds, from freezing the brush.
    private static SolidColorBrush Live()
    {
        var brush = new SolidColorBrush();
        BindingOperations.SetBinding(brush, SolidColorBrush.ColorProperty, new Binding(nameof(Color)) { Source = Current });
        return brush;
    }
}
