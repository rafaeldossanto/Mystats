using System.Windows;
using System.Windows.Controls;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>The Settings page.</summary>
public partial class SettingsView : UserControl
{
    // Under this width (a small window, or a big zoom) the menu keeps only its icons.
    private const double NarrowWidth = 640;

    /// <summary>Creates the page.</summary>
    public SettingsView() => InitializeComponent();

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Menu.Tag = e.NewSize.Width < NarrowWidth;

    // Every section starts at its top.
    private void OnSectionChanged(object sender, SelectionChangedEventArgs e) => Scroll.ScrollToTop();

    // The box opened by "Trocar" is ready to receive the paste. One that is always open does not take the focus.
    private void OnSecretBoxShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is PasswordBox { IsVisible: true, DataContext: SecretFieldViewModel { IsConfigured: true } } box)
        {
            box.Dispatcher.BeginInvoke(box.Focus);
        }
    }

    // The form of a site opens ready to type.
    private void OnSiteFormLoaded(object sender, RoutedEventArgs e) => ((TextBox)sender).Focus();
}
