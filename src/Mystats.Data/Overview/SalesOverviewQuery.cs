using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Data.Overview;

/// <summary>
/// <see cref="ISalesOverviewQuery"/> over <c>sites_sales</c>, for the sites of <see cref="MystatsSettings.EffectiveSites"/>. A
/// site and currency without a payment in the year is left out.
/// </summary>
public sealed class SalesOverviewQuery(ISiteSalesRepository sales, ISettingsStore settings, TimeProvider time) : ISalesOverviewQuery
{
    private const int MonthDays = 30;
    private const int YearDays = 365;

    /// <inheritdoc />
    public async Task<SalesOverview> GetAsync(CancellationToken cancellationToken = default)
    {
        string today = DayKey.Today(time);
        IReadOnlyList<string> month = DayKey.Range(DayKey.AddDays(today, -(MonthDays - 1)), today);
        IReadOnlyList<SiteSalesDocument> days =
            await sales.GetRangeAsync(DayKey.AddDays(today, -(YearDays - 1)), today, cancellationToken).ConfigureAwait(false);
        ILookup<string, (string Day, SiteSalesAmount Amount)> bySite = days
            .SelectMany(d => d.Amounts.Select(a => (d.Site, Line: (d.Day, a))))
            .ToLookup(d => d.Site, d => d.Line, StringComparer.Ordinal);

        return new SalesOverview(settings.Current.EffectiveSites
            .SelectMany(site => bySite[site.Id]
                .GroupBy(line => line.Amount.Currency, StringComparer.Ordinal)
                .Where(currency => currency.Any(line => line.Amount.Count > 0))
                .OrderBy(currency => currency.Key, StringComparer.Ordinal)
                .Select(currency => Of(site.Id, currency.Key, currency.ToList(), month)))
            .ToList());
    }

    private static SiteSales Of(string site, string currency, List<(string Day, SiteSalesAmount Amount)> year, IReadOnlyList<string> month)
    {
        Dictionary<string, SiteSalesAmount> recent = year
            .Where(line => string.CompareOrdinal(line.Day, month[0]) >= 0)
            .ToDictionary(line => line.Day, line => line.Amount, StringComparer.Ordinal);
        return new SiteSales(site, currency, Total(recent.Values), Total(year.Select(line => line.Amount).ToList()),
            month.Select(day => new DailyPoint<decimal>(day, recent.GetValueOrDefault(day)?.Net ?? 0)).ToList());
    }

    private static SalesTotal Total(IReadOnlyCollection<SiteSalesAmount> amounts) =>
        new(amounts.Sum(a => a.Gross), amounts.Sum(a => a.Refunds), amounts.Sum(a => a.Fees), amounts.Sum(a => a.Net), amounts.Sum(a => a.Count));
}
