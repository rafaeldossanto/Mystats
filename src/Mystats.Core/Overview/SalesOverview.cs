namespace Mystats.Core.Overview;

/// <summary>
/// What the sites sold, from Stripe. Only a site that sold something in the last 12 months is here, so a screen shows nothing
/// about sales until there is a sale. It is apart from <see cref="SitesOverview"/> because it is money: the MCP server's
/// <c>sites_overview</c> does not carry it.
/// </summary>
/// <param name="Sites">A line per site and currency, in the order of the settings.</param>
public sealed record SalesOverview(IReadOnlyList<SiteSales> Sites)
{
    /// <summary>No sales.</summary>
    public static SalesOverview Empty { get; } = new([]);
}

/// <summary>The sales of one site in one currency.</summary>
/// <param name="SiteId">The site id from settings.</param>
/// <param name="Currency">ISO 4217 code in capitals.</param>
/// <param name="Month">The last 30 days, today included.</param>
/// <param name="Year">The last 365 days, today included.</param>
/// <param name="NetSeries">What was left per day over the last 30 days; zero on a day without movement.</param>
public sealed record SiteSales(string SiteId, string Currency, SalesTotal Month, SalesTotal Year, IReadOnlyList<DailyPoint<decimal>> NetSeries);

/// <summary>Sales added up. <see cref="Gross"/> - <see cref="Refunds"/> - <see cref="Fees"/> = <see cref="Net"/>.</summary>
/// <param name="Gross">What the customers paid.</param>
/// <param name="Refunds">What went back to them (refunds, disputes) and Stripe's other adjustments; negative when more came back.</param>
/// <param name="Fees">What Stripe kept.</param>
/// <param name="Net">What was left.</param>
/// <param name="Count">How many payments.</param>
public sealed record SalesTotal(decimal Gross, decimal Refunds, decimal Fees, decimal Net, int Count);

/// <summary>Reads <see cref="SalesOverview"/>.</summary>
public interface ISalesOverviewQuery
{
    /// <summary>Reads the sales.</summary>
    Task<SalesOverview> GetAsync(CancellationToken cancellationToken = default);
}
