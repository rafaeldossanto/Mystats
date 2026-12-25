using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;

namespace Mystats.Data.Overview;

/// <summary>
/// Tells spending and income from money that only changed place, over a set of transactions of every account. On top of the
/// categories (<see cref="SpendingRules"/>), it finds both sides of the same money, because the provider often gives one of
/// them another category (a bill payment as <c>Transfers</c>, a Pix to oneself as <c>Groceries</c>):
/// <list type="bullet">
/// <item><b>bill payment</b>: a card received a payment (its category, or the text the collector recognized) and the same
/// amount left a bank account up to <see cref="PaymentDays"/> days apart;</item>
/// <item><b>own transfer</b>: the same amount left one of the owner's bank accounts and entered another, and either one side is
/// a <c>Same person transfer</c> (up to <see cref="TransferDays"/> day apart) or both are transfers of some kind on the same day.</item>
/// </list>
/// Each transaction is matched at most once, so two equal payments need two matches. Only amounts, days, accounts and
/// categories are read.
/// </summary>
public sealed class MoneyFlow
{
    /// <summary>Days a bill payment may take to show on the card.</summary>
    public const int PaymentDays = 3;

    /// <summary>Days a transfer between own accounts may take.</summary>
    public const int TransferDays = 1;

    /// <summary>Days to read before and after a period, so a pair that crosses its edge is still found.</summary>
    public const int EdgeDays = PaymentDays;

    private readonly Func<string, FinanceAccountKind> _kindOf;
    private readonly HashSet<string> _moved = new(StringComparer.Ordinal);

    private MoneyFlow(Func<string, FinanceAccountKind> kindOf)
    {
        _kindOf = kindOf;
    }

    /// <summary>Compares the transactions of every account with each other.</summary>
    /// <param name="transactions">The transactions of a period, of all accounts, with <see cref="EdgeDays"/> more on each side.</param>
    /// <param name="accounts">The accounts.</param>
    public static MoneyFlow Of(IReadOnlyCollection<FinanceTransactionDocument> transactions, IEnumerable<FinanceAccountDocument> accounts)
    {
        ArgumentNullException.ThrowIfNull(transactions);
        ArgumentNullException.ThrowIfNull(accounts);
        Dictionary<string, FinanceAccountKind> kinds = accounts.ToDictionary(a => a.ProviderId, a => a.Kind, StringComparer.Ordinal);
        var flow = new MoneyFlow(id => kinds.GetValueOrDefault(id, FinanceAccountKind.Other));

        bool IsCard(FinanceTransactionDocument t) => flow._kindOf(t.AccountId) == FinanceAccountKind.CreditCard;
        ILookup<decimal, FinanceTransactionDocument> outflows = transactions
            .Where(t => t.Direction == FinanceTransactionDirection.Out && t.Amount > 0 && !IsCard(t))
            .ToLookup(t => t.Amount);
        List<FinanceTransactionDocument> inflows = transactions
            .Where(t => t.Direction == FinanceTransactionDirection.In && t.Amount > 0)
            .OrderBy(t => t.Date, StringComparer.Ordinal).ThenBy(t => t.ProviderId, StringComparer.Ordinal)
            .ToList();

        // Payments first: money sent to an own account to pay a bill has the amount of both.
        foreach (FinanceTransactionDocument credit in inflows.Where(t => IsCard(t) && (FinanceCategories.IsCardPayment(t.Category) || t.Card?.PaymentHint == true)))
        {
            flow.Match(credit, outflows[credit.Amount], PaymentDays, t => FinanceCategories.IsCardPayment(t.Category), _ => true);
        }

        foreach (FinanceTransactionDocument received in inflows.Where(t => !IsCard(t)).OrderByDescending(t => FinanceCategories.IsOwnTransfer(t.Category)))
        {
            bool own = FinanceCategories.IsOwnTransfer(received.Category);
            flow.Match(received, outflows[received.Amount].Where(t => t.AccountId != received.AccountId), TransferDays,
                t => FinanceCategories.IsOwnTransfer(t.Category),
                t => own || FinanceCategories.IsOwnTransfer(t.Category)
                    || (t.Date == received.Date && FinanceCategories.IsTransfer(t.Category) && FinanceCategories.IsTransfer(received.Category)));
        }

        return flow;
    }

    /// <summary>Whether a transaction is spending.</summary>
    public bool IsSpending(FinanceTransactionDocument transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return SpendingRules.CountsAsSpending(transaction, _kindOf(transaction.AccountId)) && !_moved.Contains(transaction.ProviderId);
    }

    /// <summary>Whether a transaction is income.</summary>
    public bool IsIncome(FinanceTransactionDocument transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return SpendingRules.CountsAsIncome(transaction, _kindOf(transaction.AccountId)) && !_moved.Contains(transaction.ProviderId);
    }

    // The best other side: one the provider already recognized, then another transfer, then the closest day.
    private void Match(
        FinanceTransactionDocument received,
        IEnumerable<FinanceTransactionDocument> candidates,
        int days,
        Func<FinanceTransactionDocument, bool> recognized,
        Func<FinanceTransactionDocument, bool> accepts)
    {
        DateOnly day = DayKey.Parse(received.Date);
        int Apart(FinanceTransactionDocument t) => Math.Abs(DayKey.Parse(t.Date).DayNumber - day.DayNumber);
        FinanceTransactionDocument? sent = candidates
            .Where(t => !_moved.Contains(t.ProviderId) && Apart(t) <= days && accepts(t))
            .OrderByDescending(recognized)
            .ThenByDescending(t => FinanceCategories.IsTransfer(t.Category))
            .ThenBy(Apart)
            .ThenBy(t => t.ProviderId, StringComparer.Ordinal)
            .FirstOrDefault();
        if (sent is not null)
        {
            _moved.Add(sent.ProviderId);
            _moved.Add(received.ProviderId);
        }
    }
}
