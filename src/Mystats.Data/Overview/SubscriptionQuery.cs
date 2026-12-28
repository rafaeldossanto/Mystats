using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Data.Overview;

/// <summary>
/// <see cref="ISubscriptionQuery"/> over the finance transactions. What counts as spending is <see cref="MoneyFlow"/>'s, with the
/// owner's corrections (<see cref="PayeeCategories"/>), and what looks like a subscription is <see cref="SubscriptionRules"/>'s.
/// The payees are decrypted to be told apart and named on screen; never log them.
/// </summary>
public sealed class SubscriptionQuery : ISubscriptionQuery
{
    private readonly IFinanceTransactionRepository _transactions;
    private readonly IFinanceAccountRepository _accounts;
    private readonly IPayeeRuleRepository _rules;
    private readonly PayeeCategories _payees;
    private readonly TimeProvider _time;

    /// <summary>Creates the query.</summary>
    public SubscriptionQuery(
        IFinanceTransactionRepository transactions, IFinanceAccountRepository accounts, IPayeeRuleRepository rules, PayeeCategories payees, TimeProvider time)
    {
        _transactions = transactions;
        _accounts = accounts;
        _rules = rules;
        _payees = payees;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<SubscriptionOverview> GetAsync(CancellationToken cancellationToken = default)
    {
        string today = DayKey.Today(_time);
        string from = DayKey.AddDays(today, -SubscriptionRules.HistoryDays);
        IReadOnlyList<FinanceTransactionDocument> transactions = await _payees.CorrectAsync(
            await _transactions.GetDocumentsAsync(DayKey.AddDays(from, -MoneyFlow.EdgeDays), today, cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        MoneyFlow flow = MoneyFlow.Of(transactions, await _accounts.GetAllAsync(cancellationToken).ConfigureAwait(false));
        IReadOnlyList<PayeeRule> rules = await _rules.GetAllAsync(cancellationToken).ConfigureAwait(false);

        // A purchase in installments also comes back every month at the same price, and ends.
        IEnumerable<Charge> charges = transactions
            .Where(t => string.CompareOrdinal(t.Date, from) >= 0 && t.Card?.TotalInstallments is not > 1 && flow.IsSpending(t))
            .Select(t => new Charge(_transactions.ReadPayee(t) ?? "", t.Date, t.Amount, t.Category));
        return SubscriptionRules.Find(charges, rules, today);
    }
}
