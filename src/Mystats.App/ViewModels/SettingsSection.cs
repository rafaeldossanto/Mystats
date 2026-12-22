using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.ViewModels;

/// <summary>The sections of the Settings page, in the order of its menu.</summary>
public enum SettingsArea
{
    /// <summary>The window, privacy, notices and demonstration mode.</summary>
    General,

    /// <summary>Finance: Pluggy.</summary>
    Finance,

    /// <summary>AI usage.</summary>
    Ai,

    /// <summary>The list of sites and Cloudflare.</summary>
    Sites,

    /// <summary>Health: the Google login and the sleep goal.</summary>
    Health,

    /// <summary>Workouts: the Strava login.</summary>
    Training,

    /// <summary>MongoDB and collection on the server.</summary>
    Database,
}

/// <summary>One line of the Settings menu: the section's name and, under it, how it stands.</summary>
public sealed partial class SettingsSection : ObservableObject
{
    /// <summary>Creates the section.</summary>
    public SettingsSection(SettingsArea area, string title, string summary)
    {
        Area = area;
        Title = title;
        Summary = summary;
    }

    /// <summary>Which section.</summary>
    public SettingsArea Area { get; }

    /// <summary>Its name.</summary>
    public string Title { get; }

    /// <summary>What it is for, in one sentence.</summary>
    public string Summary { get; }

    /// <summary>How it stands ("pronto", "falta entrar", "desligado"…).</summary>
    [ObservableProperty]
    private string _state = string.Empty;

    /// <summary>How <see cref="State"/> is colored.</summary>
    [ObservableProperty]
    private Tone _stateTone;

    /// <summary>The section that sets up what a page shows.</summary>
    public static SettingsArea For(AppPage page) => page switch
    {
        AppPage.Finance => SettingsArea.Finance,
        AppPage.Ai => SettingsArea.Ai,
        AppPage.Sites => SettingsArea.Sites,
        AppPage.Health => SettingsArea.Health,
        _ => SettingsArea.General,
    };
}
