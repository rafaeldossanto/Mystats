using System.Globalization;
using Mystats.App.Controls;
using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Overview;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>Whether a site answered its last check.</summary>
public enum SiteState
{
    /// <summary>No check yet.</summary>
    Unknown,

    /// <summary>The last check succeeded.</summary>
    Up,

    /// <summary>The last check failed.</summary>
    Down,
}

/// <summary>Which sites the list of the Sites page shows.</summary>
public enum SiteFilter
{
    /// <summary>Every site.</summary>
    All,

    /// <summary>Only the ones whose last check failed.</summary>
    Down,

    /// <summary>Only the ones whose certificate expired or is about to.</summary>
    Certificate,
}

/// <summary>A filter of the site list, with how many sites it holds. It is a row of the side menu of the Sites space.</summary>
public sealed partial class SiteFilterOption(SiteFilter filter, string title) : ObservableObject
{
    /// <summary>The filter.</summary>
    public SiteFilter Filter { get; } = filter;

    /// <summary>The label.</summary>
    public string Title { get; } = title;

    /// <summary>What its mark says in the narrow menu.</summary>
    public Tone Mark { get; } = filter switch
    {
        SiteFilter.Down => Tone.Bad,
        SiteFilter.Certificate => Tone.Warning,
        _ => Tone.Neutral,
    };

    /// <summary>How many sites it holds, whatever the search text.</summary>
    [ObservableProperty]
    private int _count;

    /// <summary>Whether it is the filter of the list.</summary>
    [ObservableProperty]
    private bool _isInUse;

    /// <summary>Whether its table is on screen: it is in use and no site is open.</summary>
    [ObservableProperty]
    private bool _isShown;

    /// <summary>Whether a site belongs to it.</summary>
    public bool Holds(SiteBlock site) => Filter switch
    {
        SiteFilter.Down => site.State == SiteState.Down,
        SiteFilter.Certificate => site.CertificateTone != Tone.Neutral,
        _ => true,
    };
}

/// <summary>A line of the "Mais visitados" ranking.</summary>
/// <param name="Site">The site it opens.</param>
/// <param name="ValueText">Its visits in 30 days.</param>
/// <param name="Share">Those visits against the most visited site's, 0 to 1.</param>
public sealed record SiteRank(SiteBlock Site, string ValueText, double Share);

/// <summary>A line of the "Últimos 7 dias" card of a site.</summary>
/// <param name="DayText">The day: "qua 02/12".</param>
/// <param name="ValueText">Its visits.</param>
/// <param name="Share">Those visits against the best of the 7 days, 0 to 1.</param>
public sealed record SiteDay(string DayText, string ValueText, double Share);

/// <summary>A line of the "Países" card.</summary>
/// <param name="Name">The country.</param>
/// <param name="ValueText">Its traffic in 30 days.</param>
/// <param name="ShareText">Its part of all the traffic.</param>
/// <param name="Share">Its traffic against the busiest country's, 0 to 1.</param>
/// <param name="Point">Its point on the globe, or <c>null</c> when it is not a place (Tor, unknown).</param>
public sealed record CountryRank(string Name, string ValueText, string ShareText, double Share, GlobePoint? Point);

/// <summary>Where the traffic of the last 30 days came from: the globe and the "Países" card.</summary>
/// <param name="Points">The countries on the globe, the busiest first.</param>
/// <param name="Top">The busiest countries.</param>
/// <param name="CountText">How many countries there are.</param>
/// <param name="TotalText">All the traffic.</param>
/// <param name="MoreText">What the card says about the countries it leaves out, or empty.</param>
/// <param name="Note">What was counted.</param>
public sealed record SiteOrigins(
    IReadOnlyList<GlobePoint> Points, IReadOnlyList<CountryRank> Top, string CountText, string TotalText, string MoreText, string Note)
{
    /// <summary>No data: the cards are not shown.</summary>
    public static SiteOrigins Empty { get; } = new([], [], string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>Whether there is a country to show.</summary>
    public bool HasCountries => Top.Count > 0;
}

/// <summary>A line of the "Páginas mais vistas" card.</summary>
/// <param name="Path">The address of the page inside the site.</param>
/// <param name="ValueText">How many times it was opened in 30 days.</param>
/// <param name="Share">Those views against the most viewed page's, 0 to 1.</param>
public sealed record PageRank(string Path, string ValueText, double Share);

/// <summary>A line of the "De onde vêm as visitas" card.</summary>
/// <param name="Name">The site with the link, or that the visit was direct.</param>
/// <param name="ValueText">Its visits in 30 days.</param>
/// <param name="ShareText">Its part of the visits whose origin was measured.</param>
/// <param name="Share">Its visits against the biggest origin's, 0 to 1.</param>
public sealed record ReferrerRank(string Name, string ValueText, string ShareText, double Share);

/// <summary>
/// What was opened in one site and where its visits came from, last 30 days. Each card is on the page only when it has something
/// to say, and the page of all sites has neither: there the first pages would be the same ranking of sites again.
/// </summary>
/// <param name="Pages">The most viewed pages.</param>
/// <param name="Referrers">The biggest origins; empty while every visit was direct.</param>
public sealed record SiteReading(IReadOnlyList<PageRank> Pages, IReadOnlyList<ReferrerRank> Referrers)
{
    /// <summary>No data: the cards are not shown.</summary>
    public static SiteReading Empty { get; } = new([], []);

    /// <summary>Whether there is a page to show.</summary>
    public bool HasPages => Pages.Count > 0;

    /// <summary>Whether there is an origin to show.</summary>
    public bool HasReferrers => Referrers.Count > 0;

    /// <summary>Whether there is anything to show.</summary>
    public bool HasAny => HasPages || HasReferrers;
}

/// <summary>What was sold in 30 days: the chart card and the account beside it. Only a site that sells has them.</summary>
/// <param name="NetText">What was left after Stripe's fees and the refunds.</param>
/// <param name="Chart">What was left per day.</param>
/// <param name="Lines">How the net is made up, and the net of the year.</param>
public sealed record SiteMoney(string NetText, ChartModel Chart, IReadOnlyList<CardLine> Lines)
{
    /// <summary>No sales: nothing about them is shown.</summary>
    public static SiteMoney Empty { get; } = new(string.Empty, ChartModel.Empty, []);

    /// <summary>Whether there was a sale.</summary>
    public bool HasSales => Lines.Count > 0;
}

/// <summary>Visits per day with what the chart card says about them.</summary>
/// <param name="TotalText">Visits in 30 days.</param>
/// <param name="TrendText">The last 7 full days against the 7 before them, or empty.</param>
/// <param name="TrendTone">How the trend is colored.</param>
/// <param name="Chart">Visits per day, last 30 days.</param>
public sealed record SiteVisits(string TotalText, string TrendText, Tone TrendTone, ChartModel Chart);

/// <summary>One site of the Sites page: its row in the list and, once selected, its detail.</summary>
/// <param name="Id">The site id from settings; it keeps the selection when the data is read again.</param>
/// <param name="Name">Display name.</param>
/// <param name="Url">Public URL.</param>
/// <param name="State">Up, down or unknown (the colored dot).</param>
/// <param name="StateText">"no ar", "fora do ar" or "sem checagem".</param>
/// <param name="LatencyText">Response time of the last check.</param>
/// <param name="CertificateText">Days until the certificate expires, or "vencido".</param>
/// <param name="CertificateTone">Warning below 14 days.</param>
/// <param name="AvailabilityText">Availability over 7 days.</param>
/// <param name="VisitsTodayText">Visits today.</param>
/// <param name="Visits7DaysText">Visits in 7 days.</param>
/// <param name="Visits30DaysText">Visits in 30 days.</param>
/// <param name="Visits">Visits per day over 30 days: the chart of the detail.</param>
/// <param name="LastCheckText">When the last check ran and what the server answered.</param>
/// <param name="Spark">The visits per day as plain numbers, for the small bars.</param>
/// <param name="Stats">The figures of the detail; the first one opens the page.</param>
/// <param name="Facts">The lines of the "Detalhes" card.</param>
/// <param name="Week">The last 7 days, newest first, each with its share of the best of them.</param>
public sealed record SiteBlock(
    string Id,
    string Name,
    string Url,
    SiteState State,
    string StateText,
    string LatencyText,
    string CertificateText,
    Tone CertificateTone,
    string AvailabilityText,
    string VisitsTodayText,
    string Visits7DaysText,
    string Visits30DaysText,
    SiteVisits Visits,
    string LastCheckText,
    IReadOnlyList<double> Spark,
    IReadOnlyList<Kpi> Stats,
    IReadOnlyList<CardLine> Facts,
    IReadOnlyList<SiteDay> Week)
{
    /// <summary>The figure its page opens with.</summary>
    public Kpi Main => Stats[0];

    /// <summary>The figures under it.</summary>
    public IReadOnlyList<Kpi> Figures => Stats.Skip(1).ToList();

    /// <summary>Where its traffic comes from.</summary>
    public SiteOrigins Origins { get; init; } = SiteOrigins.Empty;

    /// <summary>Its most viewed pages and where its visits come from.</summary>
    public SiteReading Reading { get; init; } = SiteReading.Empty;

    /// <summary>What it sold.</summary>
    public SiteMoney Money { get; init; } = SiteMoney.Empty;

    /// <summary>What its mark says in the narrow menu, which has no room for <see cref="RowNote"/>: the state, or the certificate to renew.</summary>
    public object Mark => State == SiteState.Up && CertificateTone != Tone.Neutral ? CertificateTone : State;

    /// <summary>One or two letters that stand for it in the narrow menu: "Painel de clientes" is PC, "Portfólio" is PO.</summary>
    public string Initials
    {
        get
        {
            string[] words = Name.Split([' ', '-', '.', '_'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 2).ToArray();
            string letters = words.Length > 1 ? $"{words[0][0]}{words[^1][0]}" : Name.Trim();
            return letters[..Math.Min(2, letters.Length)].ToUpper(System.Globalization.CultureInfo.CurrentCulture);
        }
    }

    /// <summary>The address without the scheme, for the row.</summary>
    public string Host => Uri.TryCreate(Url, UriKind.Absolute, out Uri? uri) ? uri.Host + uri.AbsolutePath.TrimEnd('/') : Url;

    /// <summary>What the row in the menu says on the right: the problem, if there is one, otherwise the response time.</summary>
    public string RowNote => State != SiteState.Up ? StateText : CertificateTone != Tone.Neutral ? $"cert. {CertificateText}" : LatencyText;

    /// <summary>How <see cref="RowNote"/> is colored.</summary>
    public Tone RowNoteTone => State == SiteState.Down ? Tone.Bad : State == SiteState.Up ? CertificateTone : Tone.Neutral;

    /// <summary>The order in the list: sites that are down, then certificates to renew, then the rest.</summary>
    public int Rank => State == SiteState.Down ? 0 : CertificateTone != Tone.Neutral ? 1 : 2;
}

/// <summary>
/// The Sites area: a space of its own beside the panel, made for many sites. The side menu has the search, the filters and the
/// list (problems first); the page shows all of them together (figures, visits, ranking, table) or, once one is picked, that site.
/// </summary>
public sealed partial class SitesViewModel : AreaViewModel<SitesOverview>
{
    /// <summary>The certificate warns below this many days.</summary>
    public const int CertificateWarningDays = 14;

    /// <summary>The certificate text of a site whose certificate is past its date.</summary>
    internal const string Expired = "vencido";

    /// <summary>How many sites the overview card lists by name; the others become one line.</summary>
    public const int CardSites = 5;

    /// <summary>How many countries the "Países" card names.</summary>
    public const int RankedCountries = 8;

    /// <summary>How many pages the "Páginas mais vistas" card names.</summary>
    public const int RankedPages = 8;

    /// <summary>How many origins the "De onde vêm as visitas" card names.</summary>
    public const int RankedReferrers = 6;

    /// <summary>How many sites the ranking has.</summary>
    public const int RankedSites = 6;

    private readonly ISitesOverviewQuery _query;
    private readonly ISalesOverviewQuery _salesQuery;
    private SalesOverview _sales = SalesOverview.Empty;
    private IReadOnlyList<SiteBlock> _sites = [];
    private string? _pickedId;
    private SiteBlock? _selected;

    /// <summary>Creates the area.</summary>
    public SitesViewModel(ISitesOverviewQuery query, ISalesOverviewQuery sales, AreaContext context)
        : base(AppPage.Sites, "Sites", [SourceIds.SitesAnalytics, SourceIds.SitesUptime], context, companionIds: [SourceIds.SitesSales])
    {
        _query = query;
        _salesQuery = sales;
        CardCaption = "sites no ar";
        _selectedFilter = Filters[0];
        MarkFilters();
    }

    /// <inheritdoc />
    public override string EmptyText => "Nenhum site configurado. Cadastre seus sites em Configurações para acompanhar acessos e disponibilidade.";

    /// <summary>Every site, in the order of Settings.</summary>
    public IReadOnlyList<SiteBlock> Sites
    {
        get => _sites;
        private set => SetProperty(ref _sites, value);
    }

    /// <summary>The figures over all sites.</summary>
    [ObservableProperty]
    private IReadOnlyList<Kpi> _summary = [];

    /// <summary>The filters of the list.</summary>
    public IReadOnlyList<SiteFilterOption> Filters { get; } =
    [
        new(SiteFilter.All, "Todos os sites"),
        new(SiteFilter.Down, "Fora do ar"),
        new(SiteFilter.Certificate, "Certificado vencendo"),
    ];

    /// <summary>The filter in use.</summary>
    [ObservableProperty]
    private SiteFilterOption _selectedFilter;

    /// <summary>What to look for in the names and addresses; case and accents do not matter.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>The sites the filter and the search let through, problems first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatch))]
    private IReadOnlyList<SiteBlock> _visibleSites = [];

    /// <summary>The visits of all sites together, per day.</summary>
    [ObservableProperty]
    private SiteVisits _totalVisits = new(PtBr.Missing, string.Empty, Tone.Neutral, ChartModel.Empty);

    /// <summary>Where the traffic of all sites together comes from.</summary>
    [ObservableProperty]
    private SiteOrigins _origins = SiteOrigins.Empty;

    /// <summary>What all sites together sold.</summary>
    [ObservableProperty]
    private SiteMoney _money = SiteMoney.Empty;

    /// <summary>What went wrong with the last read of the sales, or empty.</summary>
    [ObservableProperty]
    private string _salesProblem = string.Empty;

    /// <summary>The most visited sites of the last 30 days.</summary>
    [ObservableProperty]
    private IReadOnlyList<SiteRank> _ranking = [];

    /// <summary>Whether there are sites but none passes the filter and the search.</summary>
    public bool HasNoMatch => Sites.Count > 0 && VisibleSites.Count == 0;

    /// <summary>
    /// The site that is open, or <c>null</c> while the page shows all of them. The one the user picked stays open across reads
    /// and comes back after a search that left it out. The list writes <c>null</c> when its items change, which is ignored:
    /// <see cref="ShowFilterCommand"/> closes the site.
    /// </summary>
    public SiteBlock? Selected
    {
        get => _selected;
        set
        {
            if (value is not null)
            {
                _pickedId = value.Id;
                _selected = value;
                OnSelectionChanged();
            }
        }
    }

    /// <summary>Whether a site is open (otherwise the page shows all of them).</summary>
    public bool HasSelected => Selected is not null;

    /// <summary>The title of the page: the open site, or the filter in use.</summary>
    public string PageTitle => Selected?.Name ?? (SelectedFilter.Filter == SiteFilter.All ? "Sites" : SelectedFilter.Title);

    /// <summary>The line under the title: the address of the open site, or how many sites the table has.</summary>
    public string PageSubtitle
    {
        get
        {
            if (Selected is { } site)
            {
                return $"{site.Host}, {site.LastCheckText}";
            }

            string count = VisibleSites.Count == 1 ? "1 site" : $"{VisibleSites.Count} sites";
            return SearchText.Trim() is { Length: > 0 } search ? $"{count} com “{search}”" : count;
        }
    }

    /// <summary>Opens a site (a line of the table or of the ranking).</summary>
    [RelayCommand]
    private void Open(SiteBlock site) => Selected = site;

    /// <summary>Shows the table of a filter, closing the site that was open.</summary>
    [RelayCommand]
    private void ShowFilter(SiteFilterOption? filter)
    {
        _pickedId = null;
        _selected = null;
        SelectedFilter = filter ?? SelectedFilter;
        ApplyFilter();
    }

    partial void OnSelectedFilterChanged(SiteFilterOption value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <inheritdoc />
    protected override async Task<SitesOverview> QueryAsync()
    {
        _sales = await _salesQuery.GetAsync();
        return await _query.GetAsync();
    }

    /// <inheritdoc />
    protected override void OnCompanionStatusChanged()
    {
        AreaStatus status = CompanionStatus(SourceIds.SitesSales);
        SalesProblem = status.Kind == AreaStatusKind.Error ? status.Text : string.Empty;
    }

    /// <inheritdoc />
    protected override void Project(SitesOverview overview)
    {
        HasData = overview.Sites.Count > 0;
        DateTimeOffset now = Time.GetUtcNow();
        Dictionary<string, int> places = overview.Sites.Where(s => s.Visits30Days.HasValue).OrderByDescending(s => s.Visits30Days)
            .Select((s, i) => (s.SiteId, Place: i + 1)).ToDictionary(s => s.SiteId, s => s.Place, StringComparer.Ordinal);
        string today = DayKey.Today(Time);
        Sites = overview.Sites.Select(site => Block(site, now, today, places.TryGetValue(site.SiteId, out int place) ? place : null, places.Count) with
        {
            Money = MoneyOf(_sales.Sites.Where(s => s.SiteId == site.SiteId).ToList()),
        }).ToList();
        Money = MoneyOf(_sales.Sites);
        foreach (SiteFilterOption filter in Filters)
        {
            filter.Count = Sites.Count(filter.Holds);
        }

        IReadOnlyList<DailyPoint<long?>> total = Sum(overview.Sites);
        TotalVisits = VisitsOf(Total(overview.Sites, s => s.Visits30Days), total, today);
        Origins = OriginsOf(overview.Sites);
        Summary = Stats(overview);
        Figures = Summary.Skip(1).ToList();
        long most = Math.Max(1, overview.Sites.Max(s => s.Visits30Days) ?? 0);
        Ranking = overview.Sites.Zip(Sites)
            .Where(pair => pair.First.Visits30Days is > 0)
            .OrderByDescending(pair => pair.First.Visits30Days)
            .Take(RankedSites)
            .Select(pair => new SiteRank(pair.Second, Visits(pair.First.Visits30Days), (double)pair.First.Visits30Days!.Value / most))
            .ToList();
        ApplyFilter();

        int up = Sites.Count(s => s.State == SiteState.Up);
        CardHeadline = overview.Sites.Count == 0 ? PtBr.Missing : $"{up} de {overview.Sites.Count}";

        long? visitsToday = overview.Sites.Any(s => s.VisitsToday.HasValue) ? overview.Sites.Sum(s => s.VisitsToday ?? 0) : null;
        List<CardLine> lines = [new("Visitas hoje", visitsToday is { } v ? PtBr.Integer(v) : PtBr.Missing)];
        List<string> down = Sites.Where(s => s.State == SiteState.Down).Select(s => s.Name).ToList();
        if (down.Count > 0)
        {
            lines.Add(new CardLine("Fora do ar", string.Join(", ", down), Tone.Bad));
        }

        // With many sites the card names only the first ones, problems first: the Sites page has them all.
        foreach (SiteBlock site in Sites.OrderBy(s => s.Rank).Take(CardSites))
        {
            Tone tone = site.State == SiteState.Down ? Tone.Bad : site.CertificateTone is Tone.Warning or Tone.Bad ? site.CertificateTone : Tone.Neutral;
            string[] parts = [site.StateText, site.LatencyText, site.AvailabilityText.Length > 0 && site.AvailabilityText != PtBr.Missing ? site.AvailabilityText + " em 7 dias" : string.Empty];
            lines.Add(new CardLine(site.Name, string.Join(" · ", parts.Where(p => p.Length > 0 && p != PtBr.Missing)), tone));
        }

        if (Sites.Count > CardSites)
        {
            lines.Add(new CardLine("Outros sites", $"+{Sites.Count - CardSites}"));
        }

        long? visits30 = overview.Sites.Any(s => s.Visits30Days.HasValue) ? overview.Sites.Sum(s => s.Visits30Days ?? 0) : null;
        lines.Add(new CardLine("Visitas em 30 dias", visits30 is { } v30 ? PtBr.Integer(v30) : PtBr.Missing));
        if (Money.HasSales)
        {
            lines.Add(new CardLine("Vendas, líquido em 30 dias", Money.NetText));
        }

        int? certificate = overview.Sites.Where(s => s.CertificateDaysLeft.HasValue).Select(s => s.CertificateDaysLeft).Min();
        if (certificate is { } daysLeft)
        {
            lines.Add(new CardLine("Certificado mais próximo", daysLeft == 1 ? "1 dia" : $"{daysLeft} dias", daysLeft < 14 ? Tone.Warning : Tone.Neutral));
        }

        CardLines = lines;

        // The strip: visits per day over the last 30 days (all sites), and the last 7 days.
        CardSpark = Spark(total);
        long? visits7 = overview.Sites.Any(s => s.Visits7Days.HasValue) ? overview.Sites.Sum(s => s.Visits7Days ?? 0) : null;
        CardTrend = visits7 is { } v7 ? PtBr.Integer(v7) + " visitas (7 d)" : string.Empty;
        CardTrendTone = Tone.Neutral;
    }

    /// <summary>Fills the list from the filter and the search. The picked site stays open while the list has it.</summary>
    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        VisibleSites = Sites
            .Where(site => SelectedFilter.Holds(site) && (search.Length == 0 || Matches(site.Name, search) || Matches(site.Url, search)))
            .OrderBy(site => site.Rank)
            .ToList();

        _selected = VisibleSites.FirstOrDefault(site => site.Id == _pickedId);
        OnSelectionChanged(); // always: the list drops its selection when its items change
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(Selected));
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageSubtitle));
        MarkFilters();
    }

    private void MarkFilters()
    {
        foreach (SiteFilterOption filter in Filters)
        {
            filter.IsInUse = filter == SelectedFilter;
            filter.IsShown = filter.IsInUse && Selected is null;
        }
    }

    /// <summary>Whether a text has what was searched, whatever the case and the accents.</summary>
    internal static bool Matches(string text, string search) =>
        PtBr.Culture.CompareInfo.IndexOf(text, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>The visits of every site added up per day; a day no site has a number for stays without one.</summary>
    private static IReadOnlyList<DailyPoint<long?>> Sum(IReadOnlyList<SiteOverview> sites) => sites
        .SelectMany(s => s.Visits30DaySeries)
        .GroupBy(p => p.Day, StringComparer.Ordinal)
        .OrderBy(day => day.Key, StringComparer.Ordinal)
        .Select(day => new DailyPoint<long?>(day.Key, day.Any(p => p.Value.HasValue) ? day.Sum(p => p.Value ?? 0) : null))
        .ToList();

    private static IReadOnlyList<double> Spark(IReadOnlyList<DailyPoint<long?>> days) => days.Select(p => (double)(p.Value ?? 0)).ToList();

    private static SiteVisits VisitsOf(long? total, IReadOnlyList<DailyPoint<long?>> days, string today)
    {
        (string trend, Tone tone) = WeekTrend(days, today);
        return new SiteVisits(Visits(total), trend, tone, new ChartModel(
            days.Select(p => PtBr.ShortDay(p.Day)).ToList(),
            [new ChartSeries("Visitas", days.Select(p => (double?)p.Value).ToList(), Palette.Sites)],
            v => PtBr.Compact(v),
            v => PtBr.Integer(v)));
    }

    private static IReadOnlyList<SiteDay> LastWeek(IReadOnlyList<DailyPoint<long?>> days)
    {
        List<DailyPoint<long?>> week = days.TakeLast(7).Reverse().ToList();
        double most = Math.Max(1, week.Max(p => p.Value) ?? 0);
        return week.Select(p => new SiteDay(PtBr.WeekdayDay(DayKey.Parse(p.Day)), Visits(p.Value), (p.Value ?? 0) / most)).ToList();
    }

    /// <summary>The last 7 full days against the 7 before them. Today is left out: its count is still growing.</summary>
    private static (string Text, Tone Tone) WeekTrend(IReadOnlyList<DailyPoint<long?>> days, string today)
    {
        List<long?> full = days.Where(p => string.CompareOrdinal(p.Day, today) < 0).Select(p => p.Value).TakeLast(14).ToList();
        if (full.Count < 14 || full.Take(7).Sum(v => v ?? 0) is not (> 0 and long before))
        {
            return (string.Empty, Tone.Neutral);
        }

        double change = Math.Round((full.Skip(7).Sum(v => v ?? 0) - before) / (double)before * 100, MidpointRounding.AwayFromZero);
        return change == 0 ? ("estável na semana", Tone.Neutral) : (PtBr.SignedPercent(change) + " na semana", change > 0 ? Tone.Good : Tone.Warning);
    }

    private static IReadOnlyList<Kpi> Stats(SitesOverview overview)
    {
        IReadOnlyList<SiteOverview> sites = overview.Sites;
        if (sites.Count == 0)
        {
            return [];
        }

        int up = sites.Count(s => s.LastCheck is { IsUp: true });
        int down = sites.Count(s => s.LastCheck is { IsUp: false });
        int unknown = sites.Count - up - down;
        string upCaption = down > 0 ? $"{down} fora do ar" : unknown > 0 ? $"{unknown} sem checagem" : "todos respondendo";

        SiteOverview? nearest = sites.Where(s => s.CertificateDaysLeft.HasValue).MinBy(s => s.CertificateDaysLeft);
        return
        [
            new Kpi("No ar", $"{up} de {sites.Count}", upCaption, down > 0 ? Tone.Bad : Tone.Neutral),
            new Kpi("Disponibilidade média", sites.Average(s => s.Availability7Days) is { } availability ? PtBr.Percent(availability) : PtBr.Missing, "últimos 7 dias"),
            new Kpi("Visitas hoje", Visits(Total(sites, s => s.VisitsToday)), "todos os sites"),
            new Kpi("Visitas em 7 dias", Visits(Total(sites, s => s.Visits7Days)), "todos os sites"),
            new Kpi("Certificado mais próximo", nearest is null ? PtBr.Missing : Certificate(nearest.CertificateDaysLeft), nearest?.Name ?? "sem checagem", CertificateTone(nearest?.CertificateDaysLeft)),
        ];
    }

    private static long? Total(IReadOnlyList<SiteOverview> sites, Func<SiteOverview, long?> value) =>
        sites.Any(s => value(s).HasValue) ? sites.Sum(s => value(s) ?? 0) : null;

    private static string Certificate(int? daysLeft) => daysLeft is { } days
        ? days < 0 ? Expired : days == 0 ? "hoje" : days == 1 ? "1 dia" : $"{days} dias"
        : PtBr.Missing;

    private static Tone CertificateTone(int? daysLeft) => daysLeft is { } left && left < CertificateWarningDays ? Tone.Warning : Tone.Neutral;

    private static SiteBlock Block(SiteOverview site, DateTimeOffset now, string today, int? place, int placed)
    {
        SiteState state = site.LastCheck is null ? SiteState.Unknown : site.LastCheck.IsUp ? SiteState.Up : SiteState.Down;
        string stateText = state switch
        {
            SiteState.Up => "no ar",
            SiteState.Down => "fora do ar",
            _ => "sem checagem",
        };

        string lastCheck = site.LastCheck is { } check
            ? $"checado {PtBr.Ago(check.At, now)} · {(check.HttpStatus is { } status ? $"HTTP {status}" : "sem resposta")}"
            : "ainda não foi checado";

        string latency = site.LastCheck?.LatencyMs is { } ms ? $"{PtBr.Integer(ms)} ms" : PtBr.Missing;
        string certificate = Certificate(site.CertificateDaysLeft);
        Tone certificateTone = CertificateTone(site.CertificateDaysLeft);
        string available = site.Availability7Days is { } availability ? PtBr.Percent(availability) : PtBr.Missing;
        IReadOnlyList<double> spark = Spark(site.Visits30DaySeries);
        List<DailyPoint<long?>> counted = site.Visits30DaySeries.Where(p => p.Value.HasValue).ToList();
        DailyPoint<long?>? best = counted.Where(p => p.Value > 0).OrderByDescending(p => p.Value).FirstOrDefault();

        return new SiteBlock(
            site.SiteId,
            site.Name,
            site.Url,
            state,
            stateText,
            latency,
            certificate,
            certificateTone,
            available,
            Visits(site.VisitsToday),
            Visits(site.Visits7Days),
            Visits(site.Visits30Days),
            VisitsOf(site.Visits30Days, site.Visits30DaySeries, today),
            lastCheck,
            spark,
            [
                new Kpi("Situação", stateText, site.LastCheck is { } seen ? $"checado {PtBr.Ago(seen.At, now)}" : "ainda não foi checado", state == SiteState.Down ? Tone.Bad : Tone.Neutral),
                new Kpi("Tempo de resposta", latency, "última checagem"),
                new Kpi("Disponibilidade", available, "últimos 7 dias"),
                new Kpi("Certificado", certificate, site.CertificateDaysLeft is < 0 ? "renove agora" : "até vencer", certificateTone),
                new Kpi("Visitas hoje", Visits(site.VisitsToday), $"{Visits(site.Visits7Days)} em 7 dias"),
            ],
            [
                new CardLine("Resposta do servidor", site.LastCheck is null ? PtBr.Missing : site.LastCheck.HttpStatus is { } code ? $"HTTP {code}" : "sem resposta", state == SiteState.Down ? Tone.Bad : Tone.Neutral),
                new CardLine("Média por dia", counted.Count > 0 ? PtBr.Integer(counted.Average(p => (double)p.Value!.Value)) + " visitas" : PtBr.Missing),
                new CardLine("Melhor dia", best is null ? PtBr.Missing : $"{PtBr.Integer(best.Value!.Value)} em {PtBr.ShortDay(best.Day)}"),
                new CardLine("Posição em visitas", place is { } p1 ? $"{p1}º de {placed}" : PtBr.Missing),
            ],
            LastWeek(site.Visits30DaySeries))
        {
            Origins = OriginsOf([site]),
            Reading = ReadingOf(site),
        };
    }

    private static SiteReading ReadingOf(SiteOverview site)
    {
        double mostViews = site.Pages.Count > 0 ? site.Pages[0].Views : 1;
        double mostVisits = site.Referrers.Count > 0 ? site.Referrers[0].Visits : 1;
        double measured = site.Referrers.Sum(r => r.Visits);
        return new SiteReading(
            site.Pages.Take(RankedPages).Select(p => new PageRank(PagePath(p.Path), PtBr.Integer(p.Views), p.Views / mostViews)).ToList(),
            // Only direct visits: a card with that single line says nothing.
            site.Referrers.All(r => r.Host.Length == 0)
                ? []
                : site.Referrers.Take(RankedReferrers).Select(r => new ReferrerRank(
                    r.Host.Length == 0 ? "Acesso direto" : r.Host, PtBr.Integer(r.Visits),
                    PtBr.Percent(Math.Round(100 * r.Visits / measured)), r.Visits / mostVisits)).ToList());
    }

    /// <summary>A path as people read it: the first page by its name and the accents instead of their codes.</summary>
    private static string PagePath(string path) => path == "/" ? "Página inicial" : Uri.UnescapeDataString(path);

    private SiteMoney MoneyOf(IReadOnlyList<SiteSales> sales)
    {
        if (sales.Count == 0)
        {
            return SiteMoney.Empty;
        }

        // Each currency is added up by itself. The chart has the one with the most payments.
        List<IGrouping<string, SiteSales>> currencies = sales
            .GroupBy(s => s.Currency, StringComparer.Ordinal)
            .OrderByDescending(c => c.Sum(s => s.Year.Count)).ThenBy(c => c.Key, StringComparer.Ordinal)
            .ToList();
        string Text(Func<SiteSales, decimal> value) => Display.Sensitive(string.Join(" e ", currencies.Select(c => PtBr.Money(c.Sum(value), c.Key))));

        List<CardLine> lines = [new("Faturamento", Text(s => s.Month.Gross))];
        if (sales.Any(s => s.Month.Refunds != 0))
        {
            lines.Add(new CardLine("Devoluções e ajustes", Text(s => -s.Month.Refunds)));
        }

        lines.Add(new CardLine("Taxas da Stripe", Text(s => -s.Month.Fees)));
        lines.Add(new CardLine("Lucro líquido", Text(s => s.Month.Net)));
        lines.Add(new CardLine("Pagamentos", Display.Sensitive(PtBr.Integer(sales.Sum(s => s.Month.Count)))));
        lines.Add(new CardLine("Líquido em 12 meses", Text(s => s.Year.Net)));

        string currency = currencies[0].Key;
        List<DailyPoint<decimal>> days = currencies[0]
            .SelectMany(s => s.NetSeries)
            .GroupBy(p => p.Day, StringComparer.Ordinal)
            .OrderBy(day => day.Key, StringComparer.Ordinal)
            .Select(day => new DailyPoint<decimal>(day.Key, day.Sum(p => p.Value)))
            .ToList();
        return new SiteMoney(Text(s => s.Month.Net), new ChartModel(
            days.Select(p => PtBr.ShortDay(p.Day)).ToList(),
            [new ChartSeries("Líquido", days.Select(p => (double?)(double)p.Value).ToList(), Palette.Finance)],
            v => currency == "BRL" ? PtBr.MoneyCompact(v) : PtBr.Compact(v),
            v => PtBr.Money((decimal)v, currency)), lines);
    }

    private static SiteOrigins OriginsOf(IReadOnlyList<SiteOverview> sites)
    {
        List<CountryTraffic> countries = sites
            .SelectMany(s => s.Countries)
            .GroupBy(c => c.Country, StringComparer.Ordinal)
            .Select(c => new CountryTraffic(c.Key, c.Sum(t => t.Count)))
            .OrderByDescending(c => c.Count).ThenBy(c => c.Country, StringComparer.Ordinal)
            .ToList();
        if (countries.Count == 0)
        {
            return SiteOrigins.Empty;
        }

        double total = countries.Sum(c => c.Count);
        double most = countries[0].Count;
        List<CountryRank> ranks = countries.Select(c =>
        {
            string name = Countries.NameOf(c.Country);
            string value = PtBr.Integer(c.Count);
            GlobePoint? point = Countries.Find(c.Country) is { } place
                ? new GlobePoint(new GlobePlace(place.Latitude, place.Longitude), name, value, c.Count / most)
                : null;
            return new CountryRank(name, value, PtBr.Percent(Math.Round(100 * c.Count / total)), c.Count / most, point);
        }).ToList();

        int places = ranks.Count(r => r.Point is not null);
        int more = ranks.Count - RankedCountries;
        return new SiteOrigins(
            ranks.Where(r => r.Point is not null).Select(r => r.Point!).ToList(),
            ranks.Take(RankedCountries).ToList(),
            places == 1 ? "1 país" : $"{places} países",
            PtBr.Integer(countries.Sum(c => c.Count)),
            more > 0 ? $"e mais {more}" : string.Empty,
            sites.Any(s => s.CountriesCountRobots) ? "Conta tudo o que passou pela Cloudflare, inclusive robôs." : "Conta as páginas vistas.");
    }

    private static string Visits(long? value) => value is { } v ? PtBr.Integer(v) : PtBr.Missing;
}
