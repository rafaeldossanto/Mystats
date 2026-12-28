using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Overview;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>One day of the subscription calendar.</summary>
/// <param name="Number">The day of the month.</param>
/// <param name="IsInMonth">False for the days of the months around it, which only fill the weeks.</param>
/// <param name="IsToday">Whether it is today.</param>
/// <param name="Looks">The icons of what is charged on it; empty on most days.</param>
/// <param name="IsPaid">Whether everything on it was charged already.</param>
/// <param name="Tilt">How much the icon leans, in degrees: stuck by hand, not printed.</param>
/// <param name="Tooltip">What is charged and what else is due, a line each, or <c>null</c>.</param>
/// <param name="Dates">The areas with something else on the day (a bill, an AI renewal, a certificate): a dot each.</param>
public sealed record SubscriptionCell(
    int Number, bool IsInMonth, bool IsToday, IReadOnlyList<SubscriptionLook> Looks, bool IsPaid, double Tilt, string? Tooltip, IReadOnlyList<AppPage> Dates)
{
    /// <summary>Whether the day has an icon.</summary>
    public bool HasIcon => Looks.Count > 0;

    /// <summary>Whether another icon shows behind the one in front.</summary>
    public bool HasTwo => Looks.Count > 1;

    /// <summary>The icon in front.</summary>
    public SubscriptionLook? Front => Looks.Count > 0 ? Looks[0] : null;

    /// <summary>The one that shows behind it, when the day has more than one.</summary>
    public SubscriptionLook? Behind => Looks.Count > 1 ? Looks[1] : null;

    /// <summary>What the badge says: the day and, with more than two on it, how many.</summary>
    public string Badge => Looks.Count > 2 ? $"{Number} · {Looks.Count}" : Number.ToString(PtBr.Culture);
}

/// <summary>One sheet of the calendar: a month in whole weeks, Monday first.</summary>
/// <param name="Month">Its first day.</param>
/// <param name="MonthName">The name: <c>Dezembro</c>.</param>
/// <param name="Year">The year.</param>
/// <param name="Cells">The days, seven per week.</param>
public sealed record SubscriptionSheet(DateOnly Month, string MonthName, string Year, IReadOnlyList<SubscriptionCell> Cells)
{
    /// <summary>How many weeks it takes.</summary>
    public int Weeks => Cells.Count / 7;
}

/// <summary>One line of the list beside the calendar.</summary>
/// <param name="Look">Its icon.</param>
/// <param name="Name">What it is, in full: <c>Assinatura Netflix</c>.</param>
/// <param name="DateText">When: <c>Amanhã, 18 de dez</c>.</param>
/// <param name="AmountText">How much, masked while values are hidden.</param>
/// <param name="Reason">How it is known to be a subscription.</param>
public sealed record SubscriptionLine(SubscriptionLook Look, string Name, string DateText, string AmountText, string Reason);

/// <summary>Something that only looks like a subscription, for the owner to say.</summary>
public sealed partial class SubscriptionSuggestion : ObservableObject
{
    /// <summary>Creates the question.</summary>
    public SubscriptionSuggestion(SubscriptionLook look, string payee, string name, string detail)
    {
        Look = look;
        Payee = payee;
        Detail = detail;
        _name = name;
    }

    /// <summary>Its icon.</summary>
    public SubscriptionLook Look { get; }

    /// <summary>The payee, as the bank wrote it.</summary>
    public string Payee { get; }

    /// <summary>Why it looks like one: the price, the day and in how many months.</summary>
    public string Detail { get; }

    /// <summary>What to call it. The owner can change it before saying yes.</summary>
    [ObservableProperty]
    private string _name;
}

/// <summary>
/// The desk calendar of the subscriptions: a month per sheet with the icon of each one on the day it charges, what is left to pay
/// and the list of what comes. It reads again after every read of the finance area. All members assume the UI thread.
/// </summary>
public sealed partial class SubscriptionsViewModel : ObservableObject
{
    private const int MonthsBack = 12;

    private readonly ISubscriptionQuery _query;
    private readonly DisplayState _display;
    private readonly TimeProvider _time;
    private readonly PayeeRulesViewModel _rules;
    private SubscriptionOverview? _last;
    private IReadOnlyList<AgendaRow> _dates = [];
    private DateOnly? _picked; // null: this month, also after midnight of the 31st
    private bool _loading;
    private bool _again;

    /// <summary>Creates the calendar and reads it whenever the finance area is read.</summary>
    public SubscriptionsViewModel(ISubscriptionQuery query, DisplayState display, FinanceViewModel finance, TimeProvider time)
    {
        _query = query;
        _display = display;
        _time = time;
        _rules = finance.PayeeRules;
        finance.Refreshed += (_, _) => _ = RefreshAsync();
        display.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DisplayState.HideValues))
            {
                Project();
            }
        };
    }

    /// <summary>The sheet on top, or <c>null</c> before the first read.</summary>
    [ObservableProperty]
    private SubscriptionSheet? _sheet;

    /// <summary>The big figure: what is left to pay this month, what a coming month asks for or what a past one took.</summary>
    [ObservableProperty]
    private string _total = PtBr.Missing;

    /// <summary>What the figure is.</summary>
    [ObservableProperty]
    private string _totalCaption = string.Empty;

    /// <summary>The title of the list.</summary>
    [ObservableProperty]
    private string _listTitle = "Próximas";

    /// <summary>The list: what comes in the month shown or, in a past one, what was charged.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLines))]
    private IReadOnlyList<SubscriptionLine> _lines = [];

    /// <summary>What the list says when it has no line.</summary>
    [ObservableProperty]
    private string _emptyText = string.Empty;

    /// <summary>What only looks like a subscription. Empty while values are hidden: a payee says where the owner spends.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestions))]
    private IReadOnlyList<SubscriptionSuggestion> _suggestions = [];

    /// <summary>What went wrong with the last answer, or empty.</summary>
    [ObservableProperty]
    private string _answerProblem = string.Empty;

    /// <summary>One line about all of them: how many and what they cost per month.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Whether the list goes from the most expensive to the cheapest, and not by date.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SortText))]
    private bool _sortsByAmount;

    /// <summary>Whether the list has something.</summary>
    public bool HasLines => Lines.Count > 0;

    /// <summary>Whether there is something to ask the owner.</summary>
    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>What the order button says.</summary>
    public string SortText => SortsByAmount ? "Por valor" : "Por data";

    partial void OnSortsByAmountChanged(bool value) => Project();

    /// <summary>Reads the query again. Overlapping calls are merged into one more read; a failure keeps what was shown.</summary>
    public async Task RefreshAsync()
    {
        if (_loading)
        {
            _again = true;
            return;
        }

        _loading = true;
        try
        {
            do
            {
                _again = false;
                try
                {
                    _last = await _query.GetAsync();
                    Project();
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The finance area already reports database problems; the calendar keeps its last state.
                }
            }
            while (_again);
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>Marks the other dates on the calendar: bills, AI renewals and certificates. They are in no total.</summary>
    public void Mark(IReadOnlyList<AgendaRow> dates)
    {
        _dates = dates;
        Project();
    }

    /// <summary>Turns back to the month before.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Previous() => Turn(-1);

    /// <summary>Turns to the next month.</summary>
    [RelayCommand(CanExecute = nameof(CanGoOn))]
    private void Next() => Turn(1);

    /// <summary>Changes the order of the list.</summary>
    [RelayCommand]
    private void ToggleSort() => SortsByAmount = !SortsByAmount;

    /// <summary>The owner says it is a subscription, with the name written there. It is remembered.</summary>
    [RelayCommand]
    private Task ConfirmAsync(SubscriptionSuggestion suggestion) => AnswerAsync(suggestion, true);

    /// <summary>The owner says it is not. It is not asked again.</summary>
    [RelayCommand]
    private Task RejectAsync(SubscriptionSuggestion suggestion) => AnswerAsync(suggestion, false);

    // The rules tell the finance area, which reads again and brings this calendar along.
    private async Task AnswerAsync(SubscriptionSuggestion suggestion, bool isSubscription)
    {
        bool stored = await _rules.SaySubscriptionAsync(suggestion.Payee, isSubscription, suggestion.Name);
        AnswerProblem = stored ? string.Empty : "Não foi possível salvar.";
        if (stored)
        {
            await RefreshAsync();
        }
    }

    private bool CanGoBack() => _last is not null && Shown > ThisMonth.AddMonths(-MonthsBack);

    private bool CanGoOn() => _last is not null && Shown < ThisMonth.AddMonths(SubscriptionRules.MonthsAhead);

    private DateOnly Today => DayKey.Parse(DayKey.Today(_time));

    private DateOnly ThisMonth => new(Today.Year, Today.Month, 1);

    private DateOnly Shown => _picked ?? ThisMonth;

    private void Turn(int months)
    {
        DateOnly month = Shown.AddMonths(months);
        _picked = month == ThisMonth ? null : month;
        Project();
    }

    private void Project()
    {
        if (_last is null)
        {
            return;
        }

        DateOnly today = Today;
        DateOnly month = Shown;
        IReadOnlyList<SubscriptionEvent> events = SubscriptionRules.Month(_last, month);
        SubscriptionSheet sheet = Draw(month, today, events);

        // The same month with the same icons is the same sheet: a read every minute does not draw it again.
        if (Sheet is null || !Same(Sheet, sheet))
        {
            Sheet = sheet;
        }

        string name = PtBr.Culture.DateTimeFormat.GetMonthName(month.Month);
        bool past = month < ThisMonth;
        List<SubscriptionEvent> listed = events.Where(e => e.IsPaid == past).ToList();
        bool allPaid = month == ThisMonth && listed.Count == 0 && events.Count > 0;
        Total = _display.Money(listed.Sum(e => e.Amount));
        TotalCaption = past ? $"Pago em {name}"
            : month > ThisMonth ? $"Previsto para {name}"
            : allPaid ? "Tudo pago neste mês" : "Falta pagar neste mês";
        ListTitle = past ? "Cobradas" : "Próximas";
        EmptyText = _last.Items.Count == 0 ? (_last.ToConfirm.Count > 0 ? "Nenhuma assinatura confirmada ainda." : "Nenhuma assinatura encontrada nas transações.")
            : past ? $"Nenhuma cobrança em {name}."
            : allPaid ? "Nada mais neste mês." : $"Nada previsto para {name}.";
        Lines = (SortsByAmount ? listed.OrderByDescending(e => e.Amount).ToList() : listed)
            .Select(e => new SubscriptionLine(
                SubscriptionLook.For(e.Subscription), e.Subscription.Title, DateText(DayKey.Parse(e.Day), today, e.IsPaid), _display.Money(e.Amount), Reason(e.Subscription)))
            .ToList();
        Suggestions = _display.HideValues ? [] : _last.ToConfirm.Select(Ask).ToList();
        int count = _last.Items.Count;
        Summary = count == 0 ? "Nenhuma assinatura encontrada"
            : $"{count} {(count == 1 ? "assinatura" : "assinaturas")} · {_display.Money(_last.MonthlyTotal)} por mês";
        PreviousCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
    }

    // The same question stays the same object: a read every minute does not undo a name half written.
    private SubscriptionSuggestion Ask(Subscription item)
    {
        string detail = $"{_display.Money(item.Amount)} todo dia {item.BillingDay}, em {item.Charges.Select(c => c.Day[..7]).Distinct().Count()} meses";
        return Suggestions.FirstOrDefault(s => s.Payee == item.Payee && s.Detail == detail)
            ?? new SubscriptionSuggestion(SubscriptionLook.For(item), item.Payee, item.Name, detail);
    }

    private static string Reason(Subscription item) => item.Source switch
    {
        SubscriptionSource.Owner => "Você disse que é assinatura.",
        SubscriptionSource.Service => "Serviço conhecido pelo nome.",
        SubscriptionSource.Category => $"O banco classifica como {FinanceCategories.Label(item.Category)}, e volta todo mês.",
        _ => "Parece assinatura.",
    };

    private SubscriptionSheet Draw(DateOnly month, DateOnly today, IReadOnlyList<SubscriptionEvent> events)
    {
        ILookup<string, SubscriptionEvent> byDay = events.ToLookup(e => e.Day, StringComparer.Ordinal);
        ILookup<DateOnly, AgendaRow> others = _dates.ToLookup(d => d.Day);
        DateOnly first = month.AddDays(-(((int)month.DayOfWeek + 6) % 7));
        int days = month.AddMonths(1).DayNumber - first.DayNumber;
        var cells = new List<SubscriptionCell>();
        for (int i = 0; i < (days + 6) / 7 * 7; i++)
        {
            DateOnly day = first.AddDays(i);
            bool inMonth = day.Month == month.Month;
            List<SubscriptionEvent> on = inMonth ? byDay[DayKey.ToText(day)].ToList() : [];
            List<AgendaRow> also = inMonth ? others[day].ToList() : [];
            List<string> told =
            [
                .. on.Select(e => $"{e.Subscription.Title} · {_display.Money(e.Amount)} · {(e.IsPaid ? "paga" : "prevista")}"),
                .. also.Select(d => d.Detail.Length > 0 ? $"{d.Title} · {d.Detail}" : d.Title),
            ];
            cells.Add(new SubscriptionCell(
                day.Day,
                inMonth,
                day == today,
                on.Select(e => SubscriptionLook.For(e.Subscription)).OrderBy(l => l.Symbol is null).ToList(), // a symbol says more than a letter
                on.Count > 0 && on.All(e => e.IsPaid),
                ((day.Day * 7) % 11) - 5,
                told.Count == 0 ? null : string.Join('\n', told),
                also.Select(d => d.Page).Distinct().ToList()));
        }

        string name = PtBr.Culture.DateTimeFormat.GetMonthName(month.Month);
        return new SubscriptionSheet(month, char.ToUpper(name[0], PtBr.Culture) + name[1..], month.Year.ToString(PtBr.Culture), cells);
    }

    private static bool Same(SubscriptionSheet a, SubscriptionSheet b) =>
        a.Month == b.Month && a.Cells.Count == b.Cells.Count
        && a.Cells.Zip(b.Cells).All(p => p.First with { Looks = [], Dates = [] } == p.Second with { Looks = [], Dates = [] }
            && p.First.Looks.SequenceEqual(p.Second.Looks) && p.First.Dates.SequenceEqual(p.Second.Dates));

    private static string DateText(DateOnly day, DateOnly today, bool isPaid)
    {
        string date = $"{day.Day} de {PtBr.Culture.DateTimeFormat.GetAbbreviatedMonthName(day.Month).TrimEnd('.')}";
        int days = day.DayNumber - today.DayNumber;
        string weekday = PtBr.Culture.DateTimeFormat.GetDayName(day.DayOfWeek);
        string when = days switch
        {
            0 => "Hoje",
            1 => "Amanhã",
            < 0 when !isPaid => "Esperada",
            _ => char.ToUpper(weekday[0], PtBr.Culture) + weekday[1..],
        };
        return $"{when}, {date}";
    }
}
