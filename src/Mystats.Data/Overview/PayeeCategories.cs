using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Data.Overview;

/// <summary>
/// Puts the owner's category in the place of the provider's, on read: the stored transaction keeps what the provider sent, so a
/// rule can be changed or removed at any time and also reaches the transactions already collected. Without a category rule no
/// text is decrypted. Also the <see cref="IPayeeRuleEditor"/> of the screens.
/// </summary>
public sealed class PayeeCategories : IPayeeRuleEditor
{
    /// <summary>How far back a payee is still offered to the owner, in days: more than a year, for the annual ones.</summary>
    private const int PayeeDays = 400;

    private readonly IPayeeRuleRepository _rules;
    private readonly IFinanceTransactionRepository _transactions;
    private readonly IFinanceAccountRepository _accounts;
    private readonly TimeProvider _time;

    /// <summary>Creates the service.</summary>
    public PayeeCategories(IPayeeRuleRepository rules, IFinanceTransactionRepository transactions, IFinanceAccountRepository accounts, TimeProvider time)
    {
        _rules = rules;
        _transactions = transactions;
        _accounts = accounts;
        _time = time;
    }

    /// <summary>The transactions with the owner's categories, in the same order.</summary>
    public async Task<IReadOnlyList<FinanceTransactionDocument>> CorrectAsync(
        IReadOnlyList<FinanceTransactionDocument> transactions, CancellationToken cancellationToken = default) =>
        Correct(transactions, await _rules.GetAllAsync(cancellationToken).ConfigureAwait(false), _transactions.ReadPayee);

    /// <summary>The transactions with the categories of <paramref name="rules"/>, in the same order.</summary>
    internal static IReadOnlyList<FinanceTransactionDocument> Correct(
        IReadOnlyList<FinanceTransactionDocument> transactions, IReadOnlyList<PayeeRule> rules, Func<FinanceTransactionDocument, string?> payeeOf)
    {
        ArgumentNullException.ThrowIfNull(transactions);
        Dictionary<string, string> categories = rules
            .Where(r => r.Category is not null)
            .ToDictionary(r => r.Key, r => r.Category!, StringComparer.Ordinal);
        return categories.Count == 0
            ? transactions
            : transactions
                .Select(t => categories.TryGetValue(Payees.Key(payeeOf(t)), out string? category) ? t with { Category = category } : t)
                .ToList();
    }

    /// <inheritdoc />
    public async Task<PayeeRuleBook> GetAsync(CancellationToken cancellationToken = default)
    {
        string today = DayKey.Today(_time);
        IReadOnlyList<PayeeRule> rules = await _rules.GetAllAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FinanceTransactionDocument> transactions = Correct(
            await _transactions.GetDocumentsAsync(DayKey.AddDays(today, -PayeeDays), today, cancellationToken).ConfigureAwait(false),
            rules,
            _transactions.ReadPayee);
        MoneyFlow flow = MoneyFlow.Of(transactions, await _accounts.GetAllAsync(cancellationToken).ConfigureAwait(false));
        List<PayeeOption> payees = transactions
            .Where(flow.IsSpending)
            .Select(t => (Transaction: t, Name: _transactions.ReadPayee(t)?.Trim() ?? ""))
            .GroupBy(t => Payees.Key(t.Name), StringComparer.Ordinal)
            .Where(g => g.Key.Length > 0)
            .Select(g => g.OrderBy(t => t.Transaction.Date, StringComparer.Ordinal).ThenBy(t => t.Transaction.ProviderId, StringComparer.Ordinal).Last())
            .Select(t => new PayeeOption(t.Name, t.Transaction.Category, t.Transaction.Date, t.Transaction.Amount))
            .OrderByDescending(p => p.LastDay, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal)
            .ToList();
        return new PayeeRuleBook(rules, payees);
    }

    /// <inheritdoc />
    public Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default) => _rules.SaveAsync(rule, cancellationToken);

    /// <inheritdoc />
    public Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default) => _rules.RemoveAsync(payee, cancellationToken);
}
