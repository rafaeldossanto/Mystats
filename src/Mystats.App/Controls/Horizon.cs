using System.Windows;
using System.Windows.Controls;

namespace Mystats.App.Controls;

/// <summary>
/// What a page tells the sky behind it: which element rests on the horizon and which one is its big number. The window gives
/// the sky to the page as <see cref="SkyProperty"/>, which its elements inherit.
/// </summary>
public static class Horizon
{
    /// <summary>The sky behind the page.</summary>
    public static readonly DependencyProperty SkyProperty = DependencyProperty.RegisterAttached(
        "Sky", typeof(HorizonSky), typeof(Horizon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Whether the horizon is at the bottom of this element.</summary>
    public static readonly DependencyProperty IsLineProperty = DependencyProperty.RegisterAttached(
        "IsLine", typeof(bool), typeof(Horizon), new PropertyMetadata(false, OnMarked));

    /// <summary>What the big number of the page is ("Patrimônio"); it marks the text, which the header repeats once it scrolls away.</summary>
    public static readonly DependencyProperty NumberCaptionProperty = DependencyProperty.RegisterAttached(
        "NumberCaption", typeof(string), typeof(Horizon), new PropertyMetadata(null, OnMarked));

    /// <summary>Reads <see cref="SkyProperty"/>.</summary>
    public static HorizonSky? GetSky(DependencyObject element) => (HorizonSky?)element.GetValue(SkyProperty);

    /// <summary>Writes <see cref="SkyProperty"/>.</summary>
    public static void SetSky(DependencyObject element, HorizonSky? value) => element.SetValue(SkyProperty, value);

    /// <summary>Reads <see cref="IsLineProperty"/>.</summary>
    public static bool GetIsLine(DependencyObject element) => (bool)element.GetValue(IsLineProperty);

    /// <summary>Writes <see cref="IsLineProperty"/>.</summary>
    public static void SetIsLine(DependencyObject element, bool value) => element.SetValue(IsLineProperty, value);

    /// <summary>Reads <see cref="NumberCaptionProperty"/>.</summary>
    public static string? GetNumberCaption(DependencyObject element) => (string?)element.GetValue(NumberCaptionProperty);

    /// <summary>Writes <see cref="NumberCaptionProperty"/>.</summary>
    public static void SetNumberCaption(DependencyObject element, string? value) => element.SetValue(NumberCaptionProperty, value);

    private static void OnMarked(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        element.Loaded -= OnLoaded;
        element.Loaded += OnLoaded;
        if (element.IsLoaded)
        {
            GetSky(element)?.Follow(element);
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        GetSky(element)?.Follow(element);
    }
}
