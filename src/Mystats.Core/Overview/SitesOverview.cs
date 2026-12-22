using Mystats.Core.Collection;

namespace Mystats.Core.Overview;

/// <summary>Reads the Sites area ready for the screen. Reads only MongoDB and the configured site list.</summary>
public interface ISitesOverviewQuery
{
    /// <summary>Builds the overview for today (local day).</summary>
    Task<SitesOverview> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>The Sites card and tab.</summary>
/// <param name="AnalyticsLastSuccessAt">End of the last successful <see cref="SourceIds.SitesAnalytics"/> run.</param>
/// <param name="UptimeLastSuccessAt">End of the last successful <see cref="SourceIds.SitesUptime"/> run.</param>
/// <param name="Sites">The effective sites (configured, or the demonstration ones), in configured order.</param>
public sealed record SitesOverview(DateTimeOffset? AnalyticsLastSuccessAt, DateTimeOffset? UptimeLastSuccessAt, IReadOnlyList<SiteOverview> Sites);

/// <summary>One site.</summary>
/// <param name="SiteId">The site id from settings.</param>
/// <param name="Name">Display name.</param>
/// <param name="Url">Public URL.</param>
/// <param name="LastCheck">The most recent availability check, if any.</param>
/// <param name="CertificateDaysLeft">Days until the certificate expires, from the latest check that knows it.</param>
/// <param name="Availability7Days">Percent of checks in the last 7 days that found the site up (0 to 100), <c>null</c> without checks.</param>
/// <param name="VisitsToday">Visits today, <c>null</c> when there is no data.</param>
/// <param name="Visits7Days">Visits in the last 7 days including today, <c>null</c> when there is no data.</param>
/// <param name="Visits30Days">Visits in the last 30 days including today, <c>null</c> when there is no data.</param>
/// <param name="Visits30DaySeries">Visits per day for the last 30 days including today, ascending; a day without data has a <c>null</c> value.</param>
public sealed record SiteOverview(
    string SiteId,
    string Name,
    string Url,
    SiteCheckSummary? LastCheck,
    int? CertificateDaysLeft,
    double? Availability7Days,
    long? VisitsToday,
    long? Visits7Days,
    long? Visits30Days,
    IReadOnlyList<DailyPoint<long?>> Visits30DaySeries)
{
    /// <summary>Where the traffic of the last 30 days came from, the busiest country first; empty when there is no data.</summary>
    public IReadOnlyList<CountryTraffic> Countries { get; init; } = [];

    /// <summary>
    /// Whether <see cref="Countries"/> counts every request that went through Cloudflare, robots included (a site with a zone),
    /// and not only the pages seen in a browser (a site with Web Analytics alone).
    /// </summary>
    public bool CountriesCountRobots { get; init; }

    /// <summary>The most viewed pages of the last 30 days, the most viewed first; empty when there is no data.</summary>
    public IReadOnlyList<PageTraffic> Pages { get; init; } = [];

    /// <summary>Where the visits of the last 30 days came from, the biggest first; empty when Web Analytics measured none.</summary>
    public IReadOnlyList<ReferrerTraffic> Referrers { get; init; } = [];
}

/// <summary>The views of one page.</summary>
/// <param name="Path">The path, without the domain.</param>
/// <param name="Views">How many times it was opened.</param>
public sealed record PageTraffic(string Path, long Views);

/// <summary>The visits that came from one place.</summary>
/// <param name="Host">The domain of the page with the link; empty for a direct visit.</param>
/// <param name="Visits">How many visits.</param>
public sealed record ReferrerTraffic(string Host, long Visits);

/// <summary>The traffic of one country.</summary>
/// <param name="Country">ISO 3166-1 alpha-2 code, as Cloudflare gives it (<c>T1</c> is Tor and <c>XX</c> is unknown).</param>
/// <param name="Count">How many requests, or pages seen.</param>
public sealed record CountryTraffic(string Country, long Count);

/// <summary>An availability check.</summary>
/// <param name="At">When it ran (UTC).</param>
/// <param name="IsUp">Whether the site answered successfully.</param>
/// <param name="HttpStatus">The HTTP status, when there was an answer.</param>
/// <param name="LatencyMs">Response time in milliseconds.</param>
public sealed record SiteCheckSummary(DateTimeOffset At, bool IsUp, int? HttpStatus, int? LatencyMs);
