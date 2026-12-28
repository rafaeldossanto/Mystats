using Mystats.Core.Collection;

namespace Mystats.Core.Overview;

/// <summary>One charge seen by <see cref="FinanceAnalysis.Recurring"/>: who it went to, when and how much.</summary>
/// <param name="Label">The merchant, or the description when there is no merchant, as stored.</param>
/// <param name="Day">The local day, <c>yyyy-MM-dd</c>.</param>
/// <param name="Amount">The positive amount.</param>
/// <param name="Category">The provider's category, when known.</param>
public sealed record Charge(string Label, string Day, decimal Amount, string? Category);

/// <summary>A payee charged again and again.</summary>
/// <param name="Label">The most common way it was written.</param>
/// <param name="Category">The most common category.</param>
/// <param name="Cadence"><c>weekly</c>, <c>monthly</c> or <c>irregular</c>, from the median gap between charges; <c>annual</c> when the owner said so.</param>
/// <param name="MonthsSeen">Distinct calendar months with a charge.</param>
/// <param name="Charges">How many charges.</param>
/// <param name="Total">Their sum.</param>
/// <param name="AverageAmount">Their average.</param>
/// <param name="MinAmount">The smallest.</param>
/// <param name="MaxAmount">The largest.</param>
/// <param name="LastAmount">The newest one's amount.</param>
/// <param name="FirstDay">The oldest one's day.</param>
/// <param name="LastDay">The newest one's day.</param>
/// <param name="NextExpectedDay">For a weekly, monthly or annual cadence, a week, a month or a year after the last charge.</param>
/// <param name="MonthlyAverage">The total spread over the months of the window; for an annual one, a twelfth of the last charge.</param>
/// <param name="AmountStable">Whether the amounts stay within 10% of their median.</param>
/// <param name="LikelySubscription">Monthly, stable, about once a month: what a subscription or a fixed bill looks like. Always true for an annual one.</param>
/// <param name="Active">Whether the last charge is recent enough for the cadence (it did not stop).</param>
public sealed record RecurringCharge(
    string Label,
    string? Category,
    string Cadence,
    int MonthsSeen,
    int Charges,
    decimal Total,
    decimal AverageAmount,
    decimal MinAmount,
    decimal MaxAmount,
    decimal LastAmount,
    string FirstDay,
    string LastDay,
    string? NextExpectedDay,
    decimal MonthlyAverage,
    bool AmountStable,
    bool LikelySubscription,
    bool Active);

/// <summary>Pure analysis of spending: who charges again and again. Used by the finance tools of the MCP server and by the subscriptions of the screen.</summary>
public static class FinanceAnalysis
{
    /// <summary>
    /// The key two charges share when they went to the same payee: the label folded (case and accents ignored) without digits
    /// or punctuation, so "NETFLIX.COM 12/03" and "Netflix.com 14/04" are one payee.
    /// </summary>
    public static string PayeeKey(string label) => Payees.Key(label);

    /// <summary>
    /// The payees charged in at least <paramref name="minMonths"/> distinct months of the window, largest monthly average first.
    /// </summary>
    /// <param name="charges">The spending of the window.</param>
    /// <param name="windowMonths">How many calendar months the window covers.</param>
    /// <param name="minMonths">Distinct months a payee needs.</param>
    /// <param name="today">The local day, to tell an active payee from one that stopped.</param>
    public static IReadOnlyList<RecurringCharge> Recurring(IEnumerable<Charge> charges, int windowMonths, int minMonths, string today)
    {
        ArgumentNullException.ThrowIfNull(charges);
        ArgumentOutOfRangeException.ThrowIfLessThan(windowMonths, 1);
        var result = new List<RecurringCharge>();
        foreach (IGrouping<string, Charge> payee in charges.Where(c => c.Amount > 0).GroupBy(c => PayeeKey(c.Label), StringComparer.Ordinal))
        {
            if (payee.Key.Length == 0)
            {
                continue;
            }

            List<Charge> list = payee.OrderBy(c => c.Day, StringComparer.Ordinal).ToList();
            int months = list.Select(c => c.Day[..7]).Distinct(StringComparer.Ordinal).Count();
            if (months < minMonths)
            {
                continue;
            }

            List<int> gaps = list.Zip(list.Skip(1), (a, b) => DayKey.Parse(b.Day).DayNumber - DayKey.Parse(a.Day).DayNumber)
                .Where(g => g > 0)
                .Order()
                .ToList();
            int? medianGap = gaps.Count == 0 ? null : gaps[gaps.Count / 2];
            string cadence = medianGap switch
            {
                >= 5 and <= 9 => "weekly",
                >= 25 and <= 35 => "monthly",
                _ => "irregular",
            };

            decimal[] amounts = list.Select(c => c.Amount).Order().ToArray();
            decimal median = amounts[amounts.Length / 2];
            bool stable = median > 0 && amounts.All(a => Math.Abs(a - median) <= median * 0.1m);
            decimal total = amounts.Sum();
            Charge last = list[^1];
            DateOnly lastDay = DayKey.Parse(last.Day);
            string? next = cadence switch
            {
                "weekly" => DayKey.ToText(lastDay.AddDays(7)),
                "monthly" => DayKey.ToText(lastDay.AddMonths(1)),
                _ => null,
            };
            int staleAfter = cadence switch
            {
                "weekly" => 21,
                "monthly" => 45,
                _ => 75,
            };
            bool active = DayKey.Parse(today).DayNumber - lastDay.DayNumber <= staleAfter;
            double perMonth = list.Count / (double)months;

            result.Add(new RecurringCharge(
                MostCommon(list.Select(c => c.Label.Trim())) ?? payee.Key,
                MostCommon(list.Select(c => c.Category)),
                cadence,
                months,
                list.Count,
                total,
                Math.Round(total / list.Count, 2),
                amounts[0],
                amounts[^1],
                last.Amount,
                list[0].Day,
                last.Day,
                next,
                Math.Round(total / windowMonths, 2),
                stable,
                cadence == "monthly" && stable && perMonth <= 1.5,
                active));
        }

        return Order(result);
    }

    /// <summary>How far back an annual charge is looked for, in days: a year and a month, so a late renewal still shows the last one.</summary>
    public const int AnnualDays = 395;

    /// <summary>
    /// The payees the owner said charge once a year. A payee also seen with small charges (the months before the yearly plan, or
    /// something bought on the side) is read by its large ones: those of at least half its largest.
    /// </summary>
    /// <param name="charges">The spending of the last <see cref="AnnualDays"/> days.</param>
    /// <param name="annual">The keys of the annual payees (<see cref="PayeeKey"/>).</param>
    /// <param name="today">The local day.</param>
    public static IReadOnlyList<RecurringCharge> Annual(IEnumerable<Charge> charges, IReadOnlySet<string> annual, string today)
    {
        ArgumentNullException.ThrowIfNull(charges);
        ArgumentNullException.ThrowIfNull(annual);
        var result = new List<RecurringCharge>();
        foreach (IGrouping<string, Charge> payee in charges.Where(c => c.Amount > 0).GroupBy(c => PayeeKey(c.Label), StringComparer.Ordinal).Where(g => annual.Contains(g.Key)))
        {
            decimal largest = payee.Max(c => c.Amount);
            List<Charge> list = payee.Where(c => c.Amount * 2 >= largest).OrderBy(c => c.Day, StringComparer.Ordinal).ToList();
            Charge last = list[^1];
            string next = DayKey.ToText(DayKey.Parse(last.Day).AddYears(1));
            decimal total = list.Sum(c => c.Amount);
            result.Add(new RecurringCharge(
                last.Label.Trim(),
                last.Category,
                "annual",
                list.Select(c => c.Day[..7]).Distinct(StringComparer.Ordinal).Count(),
                list.Count,
                total,
                Math.Round(total / list.Count, 2),
                list.Min(c => c.Amount),
                largest,
                last.Amount,
                list[0].Day,
                last.Day,
                next,
                Math.Round(last.Amount / 12, 2),
                list.All(c => Math.Abs(c.Amount - last.Amount) <= last.Amount * 0.1m),
                true,
                string.CompareOrdinal(DayKey.AddDays(next, AnnualDays - 365), today) >= 0));
        }

        return Order(result);
    }

    /// <summary>What is active and looks like a subscription first, then the largest monthly average.</summary>
    public static IReadOnlyList<RecurringCharge> Order(IEnumerable<RecurringCharge> charges)
    {
        ArgumentNullException.ThrowIfNull(charges);
        return charges
            .OrderByDescending(r => r.LikelySubscription && r.Active)
            .ThenByDescending(r => r.MonthlyAverage)
            .ThenBy(r => r.Label, StringComparer.Ordinal)
            .ToList();
    }

    private static string? MostCommon(IEnumerable<string?> values) => values
        .Where(v => !string.IsNullOrWhiteSpace(v))
        .GroupBy(v => v!, StringComparer.Ordinal)
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Key, StringComparer.Ordinal)
        .Select(g => g.Key)
        .FirstOrDefault();
}
