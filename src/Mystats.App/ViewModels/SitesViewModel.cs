using System.Globalization;
using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Overview;
using CommunityToolkit.Mvvm.ComponentModel;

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

/// <summary>A filter of the site list, with how many sites it holds.</summary>
public sealed partial class SiteFilterOption(SiteFilter filter, string title) : ObservableObject
{
    /// <summary>The filter.</summary>
    public SiteFilter Filter { get; } = filter;

    /// <summary>The label.</summary>
    public string Title { get; } = title;

    /// <summary>How many sites it holds, whatever the search text.</summary>
    [ObservableProperty]
    private int _count;

    /// <summary>Whether a site belongs to it.</summary>
    public bool Holds(SiteBlock site) => Filter switch
    {
        SiteFilter.Down => site.State == SiteState.Down,
        SiteFilter.Certificate => site.CertificateTone != Tone.Neutral,
        _ => true,
    };
}

/// <summary>One figure of the summary at the top of the Sites page, over all sites.</summary>
/// <param name="Label">What it is.</param>
/// <param name="Value">The figure.</param>
/// <param name="Caption">The small line under it.</param>
/// <param name="Tone">How to color the figure.</param>
public sealed record SiteStat(string Label, string Value, string Caption, Tone Tone = Tone.Neutral);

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
/// <param name="Visits30Days">Visits per day, last 30 days.</param>
/// <param name="LastCheckText">When the last check ran and what the server answered.</param>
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
    ChartModel Visits30Days,
    string LastCheckText)
{
    /// <summary>The address without the scheme, for the row.</summary>
    public string Host => Uri.TryCreate(Url, UriKind.Absolute, out Uri? uri) ? uri.Host + uri.AbsolutePath.TrimEnd('/') : Url;

    /// <summary>What the row says on the right: the problem, if there is one, otherwise the response time.</summary>
    public string RowNote => State != SiteState.Up ? StateText : CertificateTone != Tone.Neutral ? CertificateNote : LatencyText;

    private string CertificateNote => CertificateText == SitesViewModel.Expired ? $"certificado {CertificateText}" : $"certificado: {CertificateText}";

    /// <summary>How <see cref="RowNote"/> is colored.</summary>
    public Tone RowNoteTone => State == SiteState.Down ? Tone.Bad : State == SiteState.Up ? CertificateTone : Tone.Neutral;

    /// <summary>The order in the list: sites that are down, then certificates to renew, then the rest.</summary>
    public int Rank => State == SiteState.Down ? 0 : CertificateTone != Tone.Neutral ? 1 : 2;
}

/// <summary>
/// The Sites area: a space of its own beside the panel, made for many sites. A list on the left (search, filters, problems
/// first) picks the site whose detail shows on the right.
/// </summary>
public sealed partial class SitesViewModel : AreaViewModel<SitesOverview>
{
    /// <summary>The certificate warns below this many days.</summary>
    public const int CertificateWarningDays = 14;

    /// <summary>The certificate text of a site whose certificate is past its date.</summary>
    internal const string Expired = "vencido";

    /// <summary>How many sites the overview card lists by name; the others become one line.</summary>
    public const int CardSites = 5;

    private readonly ISitesOverviewQuery _query;
    private IReadOnlyList<SiteBlock> _sites = [];
    private string? _pickedId;
    private SiteBlock? _selected;

    /// <summary>Creates the area.</summary>
    public SitesViewModel(ISitesOverviewQuery query, AreaContext context)
        : base(AppPage.Sites, "Sites", [SourceIds.SitesAnalytics, SourceIds.SitesUptime], context)
    {
        _query = query;
        CardCaption = "sites no ar";
        _selectedFilter = Filters[0];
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
    private IReadOnlyList<SiteStat> _summary = [];

    /// <summary>The filters of the list.</summary>
    public IReadOnlyList<SiteFilterOption> Filters { get; } =
    [
        new(SiteFilter.All, "Todos"),
        new(SiteFilter.Down, "Fora do ar"),
        new(SiteFilter.Certificate, "Certificado"),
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

    /// <summary>Whether there are sites but none passes the filter and the search.</summary>
    public bool HasNoMatch => Sites.Count > 0 && VisibleSites.Count == 0;

    /// <summary>
    /// The site shown in detail. The one the user picked stays selected across reads and comes back after a search that left it
    /// out. The list writes <c>null</c> when its items change, which is ignored.
    /// </summary>
    public SiteBlock? Selected
    {
        get => _selected;
        set
        {
            if (value is not null)
            {
                _pickedId = value.Id;
                SetProperty(ref _selected, value);
            }
        }
    }

    partial void OnSelectedFilterChanged(SiteFilterOption value) => ApplyFilter();

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <inheritdoc />
    protected override Task<SitesOverview> QueryAsync() => _query.GetAsync();

    /// <inheritdoc />
    protected override void Project(SitesOverview overview)
    {
        HasData = overview.Sites.Count > 0;
        DateTimeOffset now = Time.GetUtcNow();
        Sites = overview.Sites.Select(site => Block(site, now)).ToList();
        foreach (SiteFilterOption filter in Filters)
        {
            filter.Count = Sites.Count(filter.Holds);
        }

        Summary = Stats(overview);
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
        int? certificate = overview.Sites.Where(s => s.CertificateDaysLeft.HasValue).Select(s => s.CertificateDaysLeft).Min();
        if (certificate is { } daysLeft)
        {
            lines.Add(new CardLine("Certificado mais próximo", daysLeft == 1 ? "1 dia" : $"{daysLeft} dias", daysLeft < 14 ? Tone.Warning : Tone.Neutral));
        }

        CardLines = lines;

        // The strip: visits per day over the last 30 days (all sites), and the last 7 days.
        int length = overview.Sites.Select(s => s.Visits30DaySeries.Count).DefaultIfEmpty(0).Max();
        CardSpark = Enumerable.Range(0, length)
            .Select(i => (double)overview.Sites.Sum(s => i < s.Visits30DaySeries.Count ? s.Visits30DaySeries[i].Value ?? 0 : 0))
            .ToList();
        long? visits7 = overview.Sites.Any(s => s.Visits7Days.HasValue) ? overview.Sites.Sum(s => s.Visits7Days ?? 0) : null;
        CardTrend = visits7 is { } v7 ? PtBr.Integer(v7) + " visitas (7 d)" : string.Empty;
        CardTrendTone = Tone.Neutral;
    }

    /// <summary>Fills the list from the filter and the search, and keeps the detail on a site that is in it.</summary>
    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        VisibleSites = Sites
            .Where(site => SelectedFilter.Holds(site) && (search.Length == 0 || Contains(site.Name, search) || Contains(site.Url, search)))
            .OrderBy(site => site.Rank)
            .ToList();

        _selected = VisibleSites.FirstOrDefault(site => site.Id == _pickedId)
            ?? VisibleSites.FirstOrDefault(site => site.Id == _selected?.Id)
            ?? VisibleSites.FirstOrDefault();
        OnPropertyChanged(nameof(Selected)); // always: the list drops its selection when its items change
    }

    private static bool Contains(string text, string search) =>
        PtBr.Culture.CompareInfo.IndexOf(text, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static IReadOnlyList<SiteStat> Stats(SitesOverview overview)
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
            new SiteStat("No ar", $"{up} de {sites.Count}", upCaption, down > 0 ? Tone.Bad : Tone.Neutral),
            new SiteStat("Disponibilidade média", sites.Average(s => s.Availability7Days) is { } availability ? PtBr.Percent(availability) : PtBr.Missing, "últimos 7 dias"),
            new SiteStat("Visitas hoje", Visits(Total(sites, s => s.VisitsToday)), "todos os sites"),
            new SiteStat("Visitas em 30 dias", Visits(Total(sites, s => s.Visits30Days)), $"{Visits(Total(sites, s => s.Visits7Days))} em 7 dias"),
            new SiteStat("Certificado mais próximo", nearest is null ? PtBr.Missing : Certificate(nearest.CertificateDaysLeft), nearest?.Name ?? "sem checagem", CertificateTone(nearest?.CertificateDaysLeft)),
        ];
    }

    private static long? Total(IReadOnlyList<SiteOverview> sites, Func<SiteOverview, long?> value) =>
        sites.Any(s => value(s).HasValue) ? sites.Sum(s => value(s) ?? 0) : null;

    private static string Certificate(int? daysLeft) => daysLeft is { } days
        ? days < 0 ? Expired : days == 0 ? "hoje" : days == 1 ? "1 dia" : $"{days} dias"
        : PtBr.Missing;

    private static Tone CertificateTone(int? daysLeft) => daysLeft is { } left && left < CertificateWarningDays ? Tone.Warning : Tone.Neutral;

    private static SiteBlock Block(SiteOverview site, DateTimeOffset now)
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

        return new SiteBlock(
            site.SiteId,
            site.Name,
            site.Url,
            state,
            stateText,
            site.LastCheck?.LatencyMs is { } ms ? $"{PtBr.Integer(ms)} ms" : PtBr.Missing,
            Certificate(site.CertificateDaysLeft),
            CertificateTone(site.CertificateDaysLeft),
            site.Availability7Days is { } availability ? PtBr.Percent(availability) : PtBr.Missing,
            Visits(site.VisitsToday),
            Visits(site.Visits7Days),
            Visits(site.Visits30Days),
            new ChartModel(
                site.Visits30DaySeries.Select(p => PtBr.ShortDay(p.Day)).ToList(),
                [new ChartSeries("Visitas", site.Visits30DaySeries.Select(p => (double?)p.Value).ToList(), Palette.At(1))],
                v => PtBr.Compact(v)),
            lastCheck);
    }

    private static string Visits(long? value) => value is { } v ? PtBr.Integer(v) : PtBr.Missing;
}
