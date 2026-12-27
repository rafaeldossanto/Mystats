using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Data.Overview;

/// <summary>
/// <see cref="IFinanceOverviewQuery"/> over the finance collections. Spending follows <see cref="MoneyFlow"/>: card purchases
/// and bank debits, without card bill payments, transfers between the owner's own accounts and money put in investments, pending
/// ones included. The month comparison is day 1 to today against day 1 to the same day of the previous month (clamped to its last
/// day). Categories are the owner's (<see cref="PayeeCategories"/>) or as Pluggy sent them, labelled by <see cref="CategorySpending.Label"/>. Cards carry their open bill
/// (<see cref="CardBillCycles"/>), next closed bill and limit.
/// </summary>
public sealed class FinanceOverviewQuery : IFinanceOverviewQuery
{
    private const int SeriesDays = 90;
    private const int BillWindowDays = 60;
    private const int TopCount = 5;
    private const int MoveCount = 15;

    private readonly IFinanceDailyRepository _daily;
    private readonly IFinanceTransactionRepository _transactions;
    private readonly IFinanceBillRepository _bills;
    private readonly IFinanceAccountRepository _accounts;
    private readonly IFinanceInvestmentRepository _investments;
    private readonly IFinanceInvestmentTransactionRepository _investmentTransactions;
    private readonly PayeeCategories _payees;
    private readonly ISyncRunStore _runs;
    private readonly TimeProvider _time;

    /// <summary>Creates the query.</summary>
    public FinanceOverviewQuery(
        IFinanceDailyRepository daily,
        IFinanceTransactionRepository transactions,
        IFinanceBillRepository bills,
        IFinanceAccountRepository accounts,
        IFinanceInvestmentRepository investments,
        IFinanceInvestmentTransactionRepository investmentTransactions,
        PayeeCategories payees,
        ISyncRunStore runs,
        TimeProvider time)
    {
        _daily = daily;
        _transactions = transactions;
        _bills = bills;
        _accounts = accounts;
        _investments = investments;
        _investmentTransactions = investmentTransactions;
        _payees = payees;
        _runs = runs;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<FinanceOverview> GetAsync(CancellationToken cancellationToken = default)
    {
        string today = DayKey.Today(_time);
        DateOnly todayDate = DayKey.Parse(today);
        DateOnly monthStart = new(todayDate.Year, todayDate.Month, 1);
        DateOnly previousStart = monthStart.AddMonths(-1);
        DateOnly previousEnd = previousStart.AddDays(Math.Min(todayDate.Day, DateTime.DaysInMonth(previousStart.Year, previousStart.Month)) - 1);

        DateTimeOffset? lastSuccess = await _runs.GetLastSuccessAsync(SourceIds.Finance, cancellationToken).ConfigureAwait(false);
        FinanceDailyDocument? latest = await _daily.GetLatestAsync(today, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FinanceDailyDocument> series = await _daily
            .GetRangeAsync(DayKey.AddDays(today, -(SeriesDays - 1)), today, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<FinanceAccountDocument> accountList = await _accounts.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, FinanceAccountDocument> accounts = accountList.ToDictionary(a => a.ProviderId, StringComparer.Ordinal);
        IReadOnlyList<FinanceBillDocument> bills = await _bills.GetAllAsync(cancellationToken).ConfigureAwait(false);

        // One read covers the spending periods and the open cycle of every card.
        Dictionary<string, OpenCycle> cycles = [];
        foreach (FinanceAccountDocument card in accountList.Where(a => a.Kind == FinanceAccountKind.CreditCard))
        {
            OpenCycle? cycle = CardBillCycles.OpenCycleAfter(bills.Where(b => b.AccountId == card.ProviderId));
            if (cycle is not null)
            {
                cycles[card.ProviderId] = cycle.Value;
            }
        }

        DateOnly spendingFrom = previousStart.AddDays(-MoneyFlow.EdgeDays);
        DateOnly readFrom = cycles.Count == 0 ? spendingFrom : new[] { spendingFrom, cycles.Values.Min(c => c.Start.AddMonths(-2)) }.Min();
        IReadOnlyList<FinanceTransactionDocument> documents = await _payees.CorrectAsync(
            await _transactions.GetDocumentsAsync(DayKey.ToText(readFrom), today, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);

        string monthStartText = DayKey.ToText(monthStart);
        string previousStartText = DayKey.ToText(previousStart);
        string previousEndText = DayKey.ToText(previousEnd);
        MoneyFlow flow = MoneyFlow.Of(documents, accountList);
        List<FinanceTransactionDocument> spending = documents
            .Where(t => string.CompareOrdinal(t.Date, previousStartText) >= 0 && flow.IsSpending(t))
            .ToList();
        var current = spending.Where(t => string.CompareOrdinal(t.Date, monthStartText) >= 0).ToList();
        var previous = spending.Where(t => string.CompareOrdinal(t.Date, previousEndText) <= 0).ToList();

        List<CategorySpending> categories = current.Select(t => Normalize(t.Category)).Concat(previous.Select(t => Normalize(t.Category))).Distinct()
            .Select(category => new CategorySpending(
                category,
                current.Where(t => Normalize(t.Category) == category).Sum(t => t.Amount),
                previous.Where(t => Normalize(t.Category) == category).Sum(t => t.Amount)))
            .OrderByDescending(c => c.Current).ThenByDescending(c => c.Previous).ThenBy(c => c.Category, StringComparer.Ordinal)
            .ToList();

        List<TopExpense> top = current
            .OrderByDescending(t => t.Amount).ThenBy(t => t.ProviderId, StringComparer.Ordinal)
            .Take(TopCount)
            .Select(_transactions.Decrypt)
            .Select(t => new TopExpense(t.Date, t.Amount, t.Description, t.Merchant, t.Category))
            .ToList();

        string billsTo = DayKey.AddDays(today, BillWindowDays);
        List<UpcomingBill> upcoming = bills
            .Where(b => b.Status != FinanceBillStatus.Paid && string.CompareOrdinal(b.DueDate, today) >= 0 && string.CompareOrdinal(b.DueDate, billsTo) <= 0)
            .OrderBy(b => b.DueDate, StringComparer.Ordinal)
            .Select(b => ToUpcoming(b, accounts))
            .ToList();

        List<CardOverview> cards = accountList
            .Where(a => a.Kind == FinanceAccountKind.CreditCard)
            .OrderBy(a => a.Institution, StringComparer.Ordinal).ThenBy(a => a.Name, StringComparer.Ordinal)
            .Select(card =>
            {
                var cardBills = bills.Where(b => b.AccountId == card.ProviderId).ToList();
                OpenCardBill? open = cycles.TryGetValue(card.ProviderId, out OpenCycle cycle)
                    ? CardBillCycles.Forecast(cycle, card, cardBills, documents, _time)
                    : null;
                FinanceBillDocument? next = CardBillCycles.NextUnpaid(cardBills);
                return new CardOverview(
                    card.ProviderId,
                    card.Institution,
                    card.Name,
                    card.CreditLimit,
                    card.AvailableCredit,
                    card.Balance,
                    open,
                    next is null ? null : ToUpcoming(next, accounts));
            })
            .ToList();

        foreach (CardOverview card in cards)
        {
            if (card.OpenBill is not { } open || open.Total <= 0
                || string.CompareOrdinal(open.CycleStart, today) > 0
                || string.CompareOrdinal(open.EstimatedDueDate, today) < 0
                || string.CompareOrdinal(open.EstimatedDueDate, billsTo) > 0
                || bills.Any(b => b.AccountId == card.AccountId && b.DueDate[..7] == open.EstimatedDueDate[..7]))
            {
                continue;
            }

            upcoming.Add(new UpcomingBill($"estimate:{card.AccountId}", card.Institution, card.Name,
                open.EstimatedDueDate, open.EstimatedClosingDate, open.Total, null)
            {
                IsEstimate = true,
                Forecast = open.Forecast,
            });
        }

        // Every movement is read: the average price of a position needs its buys from years ago.
        IReadOnlyList<FinanceInvestmentDocument> investments = await _investments.GetAllAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FinanceInvestmentTransactionDocument> movements = await _investmentTransactions
            .GetRangeAsync(null, today, null, cancellationToken).ConfigureAwait(false);

        return new FinanceOverview(
            lastSuccess,
            latest?.Day,
            latest?.TotalBalance,
            latest?.Invested,
            latest?.CardDebt,
            latest?.NetWorth,
            series.Select(d => new DailyPoint<decimal>(d.Day, d.NetWorth)).ToList(),
            new SpendingComparison(current.Sum(t => t.Amount), previous.Sum(t => t.Amount)),
            categories,
            upcoming.OrderBy(b => b.DueDate, StringComparer.Ordinal).ToList(),
            top)
        {
            Cards = cards,
            CheckingAccounts = accountList
                .Where(a => a.Kind == FinanceAccountKind.Checking)
                .OrderBy(a => a.Institution, StringComparer.Ordinal).ThenBy(a => a.ProviderId, StringComparer.Ordinal)
                .Select(a => new CheckingAccount(a.ProviderId, a.Institution, a.Balance))
                .ToList(),
            Investments = InvestmentViews.Positions(investments, movements),
            InvestmentMoves = InvestmentViews.Moves(investments, movements).Take(MoveCount).ToList(),
        };
    }

    // A blank category is no category.
    private static string? Normalize(string? category) => string.IsNullOrWhiteSpace(category) ? null : category;

    private static UpcomingBill ToUpcoming(FinanceBillDocument bill, Dictionary<string, FinanceAccountDocument> accounts)
    {
        accounts.TryGetValue(bill.AccountId, out FinanceAccountDocument? account);
        return new UpcomingBill(bill.ProviderId, account?.Institution, account?.Name, bill.DueDate, bill.ClosingDate, bill.Total, bill.MinimumPayment)
        {
            IsEstimate = bill.Status == FinanceBillStatus.Open,
        };
    }
}
