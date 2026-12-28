using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>
/// The Calendar page: the desk calendar of the subscriptions, with the other dates (bills to pay, AI plans and limits that renew,
/// certificates) marked on it and listed beside what comes.
/// </summary>
public sealed partial class CalendarViewModel
{
    private readonly NavigationState _navigation;

    /// <summary>Creates the page over the calendar of the subscriptions and the dates of the agenda.</summary>
    public CalendarViewModel(SubscriptionsViewModel subscriptions, AgendaViewModel agenda, NavigationState navigation)
    {
        ArgumentNullException.ThrowIfNull(subscriptions);
        ArgumentNullException.ThrowIfNull(agenda);
        _navigation = navigation;
        Subscriptions = subscriptions;
        Agenda = agenda;
        subscriptions.Mark(agenda.Dates);
        agenda.PropertyChanged += OnAgendaChanged;
    }

    /// <summary>The calendar, what is left to pay and the list of the subscriptions.</summary>
    public SubscriptionsViewModel Subscriptions { get; }

    /// <summary>The other dates.</summary>
    public AgendaViewModel Agenda { get; }

    /// <summary>Opens the page a date belongs to.</summary>
    [RelayCommand]
    private void Open(AgendaRow date) => _navigation.GoTo(date.Page);

    private void OnAgendaChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AgendaViewModel.Dates))
        {
            Subscriptions.Mark(Agenda.Dates);
        }
    }
}
