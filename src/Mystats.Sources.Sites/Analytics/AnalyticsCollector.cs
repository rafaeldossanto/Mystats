using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Sources.Sites.Analytics;

/// <summary>
/// Reads the traffic of the configured sites from the Cloudflare GraphQL Analytics API every hour and keeps it in
/// <c>sites_daily</c>.
/// <list type="bullet">
/// <item>A site with a <c>CloudflareZoneId</c> gets the zone datasets: requests, unique visitors, bytes and requests per country
/// of everyone, robots included, and the visits, page views and pages of browsers (<see cref="BrowserVisits"/>).</item>
/// <item>A site with a <c>WebAnalyticsSiteTag</c> and a <c>CloudflareAccountId</c> gets the Web Analytics dataset: visits, page
/// views, pages, countries and where the visits came from.</item>
/// </list>
/// When a site has both, the zone gives the visits and the pages, because Web Analytics keeps a sample of about 1 in 10 and most
/// days of a small site come out as zero; only Web Analytics knows the origins. On a day without a single request through the
/// zone (a domain without the proxy), Web Analytics gives everything.
/// A site with no day read yet in the last 30 is read for 30 days; otherwise from the last day read, and at least the last 3,
/// because recent days still change. The sampled datasets are read 3 days at a time: a longer window loses more.
/// <b>The day is Cloudflare's UTC date</b> (<c>yyyy-MM-dd</c>), not the PC's local day. A day Cloudflare returns nothing for
/// is stored as zero, and a field a failed dataset did not provide keeps its stored value.
/// <para>
/// A GraphQL error for one site (dataset outside the plan, window too large) does not stop the others: the run ends with a
/// <see cref="CollectorErrorKind.ProviderError"/> of fixed text. The messages never carry a domain, zone, account or token.
/// </para>
/// </summary>
internal sealed class AnalyticsCollector : ICollector
{
    /// <summary>Days read for a site with no data yet.</summary>
    public const int FirstRunDays = 30;

    /// <summary>Days re-read on every later run.</summary>
    public const int RefreshDays = 3;

    private readonly CloudflareClient _client;
    private readonly ISitesDailyRepository _daily;

    /// <summary>Creates the collector.</summary>
    public AnalyticsCollector(CloudflareClient client, ISitesDailyRepository daily)
    {
        _client = client;
        _daily = daily;
    }

    /// <inheritdoc />
    public string SourceId => SourceIds.SitesAnalytics;

    /// <inheritdoc />
    public TimeSpan DefaultInterval { get; } = SourceDefaults.Interval(SourceIds.SitesAnalytics);

    /// <inheritdoc />
    public async Task<int> CollectAsync(CollectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        List<SiteSettings> sites = context.Settings.Sites
            .Where(s => !string.IsNullOrWhiteSpace(s.Id) && (HasZone(s) || HasWebAnalytics(s)))
            .DistinctBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
        if (sites.Count == 0)
        {
            throw new CollectorException(
                CollectorErrorKind.NotConfigured,
                "Nenhum site tem zona ou Web Analytics da Cloudflare configurado (o Web Analytics também precisa do ID da conta).");
        }

        _client.EnsureConfigured();

        // Cloudflare's days are UTC dates.
        DateOnly today = DateOnly.FromDateTime(context.Time.GetUtcNow().UtcDateTime);
        DateOnly firstRunStart = today.AddDays(1 - FirstRunDays);
        IReadOnlyList<SitesDailyDocument> stored =
            await _daily.GetRangeAsync(DayKey.ToText(firstRunStart), DayKey.ToText(today), cancellationToken).ConfigureAwait(false);

        int written = 0;
        int failedSites = 0;
        foreach (SiteSettings site in sites)
        {
            Dictionary<string, SitesDailyDocument> known = stored
                .Where(d => d.Site == site.Id)
                .GroupBy(d => d.Day, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
            DateOnly refreshStart = today.AddDays(1 - RefreshDays);
            string? lastRead = known.Values.Where(d => d.Countries is not null && d.Pages is not null).Max(d => d.Day);
            DateOnly from = lastRead is null ? firstRunStart : DayKey.Parse(lastRead) is var last && last < refreshStart ? last : refreshStart;

            (IReadOnlyList<SitesDailyDocument> documents, bool failed) =
                await ReadSiteAsync(site, known, from, today, cancellationToken).ConfigureAwait(false);
            failedSites += failed ? 1 : 0;
            if (documents.Count > 0)
            {
                written += await _daily.UpsertAsync(documents, cancellationToken).ConfigureAwait(false);
            }
        }

        if (failedSites > 0)
        {
            throw new CollectorException(
                CollectorErrorKind.ProviderError,
                "A Cloudflare não devolveu os dados de um ou mais sites (o plano ou o período pode não permitir).");
        }

        return written;
    }

    private static bool HasZone(SiteSettings site) => !string.IsNullOrWhiteSpace(site.CloudflareZoneId);

    private static bool HasWebAnalytics(SiteSettings site) =>
        !string.IsNullOrWhiteSpace(site.WebAnalyticsSiteTag) && !string.IsNullOrWhiteSpace(site.CloudflareAccountId);

    private async Task<(IReadOnlyList<SitesDailyDocument> Documents, bool Failed)> ReadSiteAsync(
        SiteSettings site,
        Dictionary<string, SitesDailyDocument> known,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> days = DayKey.Range(DayKey.ToText(from), DayKey.ToText(to));
        Dictionary<string, SitesDailyDocument> fresh = days.ToDictionary(
            d => d,
            d => known.GetValueOrDefault(d) ?? new SitesDailyDocument { Site = site.Id, Day = d },
            StringComparer.Ordinal);
        var touched = new HashSet<string>(StringComparer.Ordinal);
        bool failed = false;
        bool browsersFailed = false;

        if (HasZone(site))
        {
            string zone = site.CloudflareZoneId!.Trim();
            IReadOnlyList<ZoneDay>? rows = await _client.GetZoneDaysAsync(zone, from, to, cancellationToken).ConfigureAwait(false);
            if (rows is null)
            {
                failed = true;
            }
            else
            {
                Dictionary<string, ZoneDay> byDay = Sum(rows, d => d.Day, (a, b) => new ZoneDay(a.Day, a.Requests + b.Requests, a.UniqueVisitors + b.UniqueVisitors, a.Bytes + b.Bytes, [.. a.Countries, .. b.Countries]));
                foreach (string day in days)
                {
                    ZoneDay row = byDay.GetValueOrDefault(day) ?? new ZoneDay(day, 0, 0, 0, []);
                    fresh[day] = fresh[day] with
                    {
                        Requests = row.Requests,
                        UniqueVisitors = row.UniqueVisitors,
                        Bytes = row.Bytes,
                        Countries = row.Countries,
                    };
                    touched.Add(day);
                }
            }

            IReadOnlyList<BrowserDay>? browsers = await ReadInWindowsAsync(
                from, to, (start, end) => _client.GetBrowserDaysAsync(zone, start, end, cancellationToken), d => d.Day).ConfigureAwait(false);
            if (browsers is null)
            {
                failed = browsersFailed = true;
            }
            else
            {
                Dictionary<string, BrowserDay> byDay = browsers.ToDictionary(d => d.Day, StringComparer.Ordinal);
                string refreshStart = DayKey.ToText(to.AddDays(1 - RefreshDays));
                foreach (string day in days)
                {
                    // No page on a recent day that had requests is a zero. On an older day, or without any request, it is not known.
                    long? nobody = fresh[day].Requests > 0 && string.CompareOrdinal(day, refreshStart) >= 0 ? 0 : null;
                    BrowserDay row = byDay.GetValueOrDefault(day) ?? new BrowserDay(day, nobody, nobody, []);
                    fresh[day] = fresh[day] with { Visits = row.Visits, PageViews = row.PageViews, Pages = row.Pages };
                    touched.Add(day);
                }
            }
        }

        if (HasWebAnalytics(site))
        {
            string account = site.CloudflareAccountId!.Trim();
            string tag = site.WebAnalyticsSiteTag!.Trim();
            IReadOnlyList<WebAnalyticsDay>? rows = await ReadInWindowsAsync(
                from, to, (start, end) => _client.GetWebAnalyticsDaysAsync(account, tag, start, end, cancellationToken), d => d.Day).ConfigureAwait(false);
            if (rows is null)
            {
                failed = true;
            }
            else
            {
                Dictionary<string, WebAnalyticsDay> byDay = Sum(rows, d => d.Day, (a, b) => a with { Visits = a.Visits + b.Visits, PageViews = a.PageViews + b.PageViews });
                foreach (string day in days)
                {
                    WebAnalyticsDay row = byDay.GetValueOrDefault(day) ?? new WebAnalyticsDay(day, 0, 0, [], [], []);
                    SitesDailyDocument document = fresh[day] with { Referrers = row.Referrers };
                    bool withoutProxy = !HasZone(site) || document.Requests == 0;
                    if (withoutProxy)
                    {
                        document = document with { Visits = row.Visits, PageViews = row.PageViews, Pages = row.Pages, Countries = row.Countries };
                    }
                    else if (browsersFailed && document.Pages is null)
                    {
                        // Better than nothing until the zone answers: the day stays without pages, so it is read again.
                        document = document with { Visits = row.Visits, PageViews = row.PageViews };
                    }

                    fresh[day] = document;
                    touched.Add(day);
                }
            }
        }

        return (days.Where(touched.Contains).Select(d => fresh[d]).ToList(), failed);
    }

    /// <summary>Reads a period a few days at a time; <c>null</c> when one of the reads fails.</summary>
    private static async Task<IReadOnlyList<T>?> ReadInWindowsAsync<T>(
        DateOnly from, DateOnly to, Func<DateOnly, DateOnly, Task<IReadOnlyList<T>?>> read, Func<T, string> day)
    {
        var rows = new List<T>();
        for (DateOnly start = from; start <= to; start = start.AddDays(RefreshDays))
        {
            DateOnly end = start.AddDays(RefreshDays - 1);
            if (await read(start, end < to ? end : to).ConfigureAwait(false) is not { } window)
            {
                return null;
            }

            // A day belongs to one window only, so it is never added up twice.
            (string first, string last) = (DayKey.ToText(start), DayKey.ToText(end));
            rows.AddRange(window.Where(r => string.CompareOrdinal(day(r), first) >= 0 && string.CompareOrdinal(day(r), last) <= 0));
        }

        return rows;
    }

    /// <summary>Rows by day, adding up duplicates of the same day (the caller reads only the days of its window).</summary>
    private static Dictionary<string, T> Sum<T>(IEnumerable<T> rows, Func<T, string> day, Func<T, T, T> add)
    {
        var result = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (T row in rows)
        {
            string key = day(row);
            result[key] = result.TryGetValue(key, out T? existing) ? add(existing, row) : row;
        }

        return result;
    }
}
