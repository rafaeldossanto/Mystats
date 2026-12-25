using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Data.Overview;

/// <summary>
/// <see cref="IActivityQuery"/> over <c>ai_daily</c> and the finance transactions. Spending follows <see cref="SpendingRules"/>,
/// with the owner's categories and pairs matched by <see cref="MoneyFlow"/>, as in <see cref="FinanceOverviewQuery"/>. Only
/// dates and amounts leave it; text is decrypted only to find the payees the owner gave a category.
/// </summary>
public sealed class ActivityQuery : IActivityQuery
{
    private readonly IAiDailyRepository _ai;
    private readonly IFinanceTransactionRepository _transactions;
    private readonly IFinanceAccountRepository _accounts;
    private readonly PayeeCategories _payees;
    private readonly TimeProvider _time;

    /// <summary>Creates the query.</summary>
    public ActivityQuery(IAiDailyRepository ai, IFinanceTransactionRepository transactions, IFinanceAccountRepository accounts, PayeeCategories payees, TimeProvider time)
    {
        _ai = ai;
        _transactions = transactions;
        _accounts = accounts;
        _payees = payees;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<ActivityOverview> GetAsync(CancellationToken cancellationToken = default)
    {
        string today = DayKey.Today(_time);
        string from = ActivityCalendar.FirstDay(today);
        IReadOnlyList<string> days = DayKey.Range(from, today);

        IReadOnlyList<AiDailyDocument> usage = await _ai.GetRangeAsync(from, today, cancellationToken).ConfigureAwait(false);
        Dictionary<string, long> tokens = usage.GroupBy(u => u.Day, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(u => u.TotalTokens), StringComparer.Ordinal);

        IReadOnlyList<FinanceTransactionDocument> transactions = await _payees.CorrectAsync(
            await _transactions.GetDocumentsAsync(DayKey.AddDays(from, -MoneyFlow.EdgeDays), today, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        MoneyFlow flow = MoneyFlow.Of(transactions, await _accounts.GetAllAsync(cancellationToken).ConfigureAwait(false));
        Dictionary<string, decimal> spending = transactions
            .Where(flow.IsSpending)
            .GroupBy(t => t.Date, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(t => t.Amount), StringComparer.Ordinal);

        return new ActivityOverview(
            from,
            today,
            days.Select(d => new DailyPoint<long>(d, tokens.GetValueOrDefault(d))).ToList(),
            days.Select(d => new DailyPoint<decimal>(d, spending.GetValueOrDefault(d))).ToList());
    }
}
