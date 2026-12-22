using Mystats.Data.Documents;

namespace Mystats.Sources.Sites.Analytics;

/// <summary>Pages one kind of browser opened on one day of a zone. The user agent is only compared, never kept.</summary>
internal sealed record PageRow(string Day, string UserAgent, string Path, long Views, long Visits, double SampleInterval);

/// <summary>Styles, scripts, fonts and images one kind of browser fetched on one day of a zone.</summary>
internal sealed record AssetRow(string Day, string UserAgent, long Count);

/// <summary>One day of a zone without the robots. <c>null</c> numbers: Cloudflare kept too small a sample of that day.</summary>
internal sealed record BrowserDay(string Day, long? Visits, long? PageViews, IReadOnlyList<SitePageDocument> Pages);

/// <summary>
/// Tells the visits of browsers from the ones of robots in the requests of a zone. Most robots of a small site say they are a
/// common browser, so the name is no proof. What gives them away is that they fetch the page and nothing else, while a browser
/// also fetches what the page needs to be drawn. A user agent counts on a day when it fetched at least one style, script, font or
/// image for every <see cref="PagesPerAsset"/> pages (a browser has part of them in its cache). It is an estimate: a robot that
/// draws the page is still counted, and a browser that had everything in its cache is not.
/// </summary>
internal static class BrowserVisits
{
    /// <summary>Most pages per asset fetched for a user agent to be a browser.</summary>
    public const int PagesPerAsset = 4;

    /// <summary>Fewest records of a sampled day (Cloudflare keeps 1 in 10 of the older ones) for its numbers to mean something.</summary>
    public const int FewestSamples = 100;

    /// <summary>The days that have pages, with the robots left out.</summary>
    public static IReadOnlyList<BrowserDay> Count(IEnumerable<PageRow> pages, IEnumerable<AssetRow> assets)
    {
        Dictionary<(string, string), long> fetched = assets
            .GroupBy(a => (a.Day, a.UserAgent)).ToDictionary(g => g.Key, g => g.Sum(a => a.Count));

        return pages.GroupBy(p => p.Day, StringComparer.Ordinal).Select(day =>
        {
            double views = day.Sum(p => (double)p.Views);
            double samples = day.Sum(p => p.Views / Math.Max(1, p.SampleInterval));
            if (samples < FewestSamples && views > samples * 2)
            {
                return new BrowserDay(day.Key, null, null, []);
            }

            List<PageRow> browsers = day.GroupBy(p => p.UserAgent, StringComparer.Ordinal)
                .Where(agent => fetched.GetValueOrDefault((day.Key, agent.Key)) * PagesPerAsset >= agent.Sum(p => p.Views))
                .SelectMany(agent => agent)
                .ToList();
            return new BrowserDay(day.Key, browsers.Sum(p => p.Visits), browsers.Sum(p => p.Views),
                TrafficRows.Pages(browsers.Select(p => ((string?)p.Path, (long?)p.Views))));
        }).ToList();
    }
}

/// <summary>The lists kept with a day: bounded, because anyone can ask a site for any address.</summary>
internal static class TrafficRows
{
    /// <summary>Most pages and most origins kept per day.</summary>
    public const int PerDay = 50;

    /// <summary>Longest path and longest domain kept.</summary>
    public const int MaxLength = 200;

    /// <summary>The most viewed pages, one line each.</summary>
    public static List<SitePageDocument> Pages(IEnumerable<(string? Path, long? Views)> rows) =>
        Add(rows).Where(r => r.Text.Length > 0).Take(PerDay).Select(r => new SitePageDocument { Path = r.Text, Views = r.Count }).ToList();

    /// <summary>The biggest origins, one line each. The one without a domain is the direct visits.</summary>
    public static List<SiteReferrerDocument> Referrers(IEnumerable<(string? Host, long? Visits)> rows) =>
        Add(rows.Select(r => (Domain(r.Host), r.Visits))).Take(PerDay).Select(r => new SiteReferrerDocument { Host = r.Text, Visits = r.Count }).ToList();

    private static string? Domain(string? host)
    {
        string? domain = host?.ToLowerInvariant();
        return domain?.StartsWith("www.", StringComparison.Ordinal) == true ? domain[4..] : domain;
    }

    private static IEnumerable<(string Text, long Count)> Add(IEnumerable<(string? Text, long? Count)> rows) => rows
        .Where(r => r.Count > 0)
        .GroupBy(r => Clean(r.Text), StringComparer.Ordinal)
        .Select(g => (Text: g.Key, Count: g.Sum(r => r.Count!.Value)))
        .OrderByDescending(r => r.Count).ThenBy(r => r.Text, StringComparer.Ordinal);

    private static string Clean(string? text)
    {
        string clean = string.Concat((text ?? "").Where(c => !char.IsControl(c)));
        return clean.Length <= MaxLength ? clean : clean[..MaxLength];
    }
}
