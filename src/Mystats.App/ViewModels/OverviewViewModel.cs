using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>The overview page: one card per area, each a view of that area's view model, and the picked one's figure on top.</summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly NavigationState _navigation;

    /// <summary>Creates the page.</summary>
    public OverviewViewModel(
        FinanceViewModel finance, AiViewModel ai, SitesViewModel sites, HealthViewModel health, AlertsViewModel alerts, NavigationState navigation,
        ActivityViewModel? activity = null, AgendaViewModel? agenda = null)
    {
        _navigation = navigation;
        Ai = ai;
        Alerts = alerts;
        Activity = activity;
        Agenda = agenda;
        Areas = [finance, ai, sites, health];
        Strip = [health.Sleep, finance, ai, sites, health];
        _picked = finance;
    }

    /// <summary>The cards of the row at the top, in order: last night's sleep, then one per area.</summary>
    public IReadOnlyList<object> Strip { get; }

    /// <summary>The card in the middle of the row, whose figure is the big number and whose colour lights the page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpenText))]
    private object _picked;

    /// <summary>The label of the button that opens the picked card's page.</summary>
    public string OpenText => "Abrir " + (Picked is StripTile tile ? tile.Title : ((AreaViewModel)Picked).Title);

    /// <summary>The AI area, for its limits.</summary>
    public AiViewModel Ai { get; }

    /// <summary>The alerts, listed under the bell.</summary>
    public AlertsViewModel Alerts { get; }

    /// <summary>The GitHub-style calendar of tokens and spending (<c>null</c> in tests that do not need it).</summary>
    public ActivityViewModel? Activity { get; }

    /// <summary>The "Próximos dias" block (<c>null</c> in tests that do not need it).</summary>
    public AgendaViewModel? Agenda { get; }

    /// <summary>The areas, in display order: the blocks at the end of the page.</summary>
    public IReadOnlyList<AreaViewModel> Areas { get; }

    /// <summary>Opens the page of an area.</summary>
    [RelayCommand]
    private void Open(object item)
    {
        if (item is AreaViewModel area)
        {
            _navigation.GoTo(area.Page);
        }
        else if (item is StripTile tile)
        {
            _navigation.GoTo(tile.Page);
        }
    }
}
