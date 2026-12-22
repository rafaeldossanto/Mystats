namespace Mystats.Data.Documents;

/// <summary>Analytics of one site on one day (<c>sites_daily</c>). Unique key: (<see cref="Site"/>, <see cref="Day"/>).</summary>
public sealed record SitesDailyDocument
{
    /// <summary>The site id from settings.</summary>
    public string Site { get; init; } = "";

    /// <summary>The local day, <c>yyyy-MM-dd</c>.</summary>
    public string Day { get; init; } = "";

    /// <summary>
    /// Visits of browsers, robots left out as far as they can be told apart. <c>null</c> when nobody measured them, or when only a
    /// sample too small to mean anything was left.
    /// </summary>
    public long? Visits { get; init; }

    /// <summary>Pages opened in those visits.</summary>
    public long? PageViews { get; init; }

    /// <summary>Requests (zone analytics).</summary>
    public long? Requests { get; init; }

    /// <summary>Unique visitors.</summary>
    public long? UniqueVisitors { get; init; }

    /// <summary>Bytes served.</summary>
    public long? Bytes { get; init; }

    /// <summary>
    /// Traffic per country: the requests of the zone, or the page views of Web Analytics for a site without one. <c>null</c>
    /// on a day read before countries were kept; empty on a day without traffic.
    /// </summary>
    public IReadOnlyList<SiteCountryDocument>? Countries { get; init; }

    /// <summary>The most viewed pages. <c>null</c> on a day read before pages were kept; empty on a day without any.</summary>
    public IReadOnlyList<SitePageDocument>? Pages { get; init; }

    /// <summary>Where the visits came from (only Web Analytics tells). <c>null</c> when it was not read; empty without visits.</summary>
    public IReadOnlyList<SiteReferrerDocument>? Referrers { get; init; }
}

/// <summary>A page in a <see cref="SitesDailyDocument"/>.</summary>
public sealed record SitePageDocument
{
    /// <summary>The path, without the domain and without anything after a <c>?</c>.</summary>
    public string Path { get; init; } = "";

    /// <summary>How many times it was opened.</summary>
    public long Views { get; init; }
}

/// <summary>An origin of visits in a <see cref="SitesDailyDocument"/>.</summary>
public sealed record SiteReferrerDocument
{
    /// <summary>The domain the visit came from; empty for a visit that came from nowhere known (typed, a bookmark, an app).</summary>
    public string Host { get; init; } = "";

    /// <summary>Visits.</summary>
    public long Visits { get; init; }
}

/// <summary>The traffic of one country in a <see cref="SitesDailyDocument"/>.</summary>
public sealed record SiteCountryDocument
{
    /// <summary>ISO 3166-1 alpha-2 code, as Cloudflare gives it.</summary>
    public string Country { get; init; } = "";

    /// <summary>Requests, or page views.</summary>
    public long Count { get; init; }
}

/// <summary>
/// An availability check (<c>sites_checks</c>). Unique key: (<see cref="Site"/>, <see cref="At"/>);
/// expires 30 days after <see cref="At"/> (TTL index).
/// </summary>
public sealed record SiteCheckDocument
{
    /// <summary>The site id from settings.</summary>
    public string Site { get; init; } = "";

    /// <summary>When the check ran (UTC).</summary>
    public DateTimeOffset At { get; init; }

    /// <summary>Whether the site answered successfully.</summary>
    public bool IsUp { get; init; }

    /// <summary>HTTP status of the answer.</summary>
    public int? HttpStatus { get; init; }

    /// <summary>Response time in milliseconds.</summary>
    public int? LatencyMs { get; init; }

    /// <summary>Days until the TLS certificate expires.</summary>
    public int? CertificateDaysLeft { get; init; }
}

/// <summary>
/// The sales of one site on one day (<c>sites_sales</c>). Unique key: (<see cref="Site"/>, <see cref="Day"/>). A day that was
/// read and had no movement is stored too, without amounts, so the last day stored is the last day read.
/// </summary>
public sealed record SiteSalesDocument
{
    /// <summary>The site id from settings.</summary>
    public string Site { get; init; } = "";

    /// <summary>The local day, <c>yyyy-MM-dd</c>.</summary>
    public string Day { get; init; } = "";

    /// <summary>
    /// Tells the key the day was read with from another one (a few digits of its hash): a site that gets the key of another
    /// Stripe account is read again from the start.
    /// </summary>
    public string KeyMark { get; init; } = "";

    /// <summary>The day's amounts, one line per currency.</summary>
    public IReadOnlyList<SiteSalesAmount> Amounts { get; init; } = [];
}

/// <summary>
/// The amounts of one currency in a <see cref="SiteSalesDocument"/>. <see cref="Gross"/> - <see cref="Refunds"/> -
/// <see cref="Fees"/> = <see cref="Net"/>.
/// </summary>
public sealed record SiteSalesAmount
{
    /// <summary>ISO 4217 code in capitals.</summary>
    public string Currency { get; init; } = "";

    /// <summary>What the customers paid.</summary>
    public decimal Gross { get; init; }

    /// <summary>What went back to them, and Stripe's other adjustments.</summary>
    public decimal Refunds { get; init; }

    /// <summary>What Stripe kept.</summary>
    public decimal Fees { get; init; }

    /// <summary>What was left.</summary>
    public decimal Net { get; init; }

    /// <summary>How many payments.</summary>
    public int Count { get; init; }
}
