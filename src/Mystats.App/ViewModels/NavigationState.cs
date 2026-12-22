using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.ViewModels;

/// <summary>The page being shown. A singleton shared by the shell and the pages that link to Settings.</summary>
public sealed partial class NavigationState : ObservableObject
{
    [ObservableProperty]
    private AppPage _current = AppPage.Overview;

    /// <summary>Raised when a link asks for the Settings of a page, before <see cref="Current"/> changes.</summary>
    public event EventHandler<AppPage>? SettingsRequested;

    /// <summary>Shows a page.</summary>
    public void GoTo(AppPage page) => Current = page;

    /// <summary>Shows the Settings page in the section that sets up <paramref name="page"/>.</summary>
    public void GoToSettingsOf(AppPage page)
    {
        SettingsRequested?.Invoke(this, page);
        GoTo(AppPage.Settings);
    }
}
