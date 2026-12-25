using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;

namespace Mystats.Data.Overview;

/// <summary>
/// What counts as spending and as income, by the category alone. Money out of a credit card or a bank account is spending, except:
/// <list type="bullet">
/// <item>paying a card bill from a bank account (<c>Credit card payment</c> on a non-card account): the purchases are already
/// counted on the card (the Wallet's rule, <c>BankingAggregates.spendingByCategory</c>);</item>
/// <item>a transfer between the owner's own accounts (<c>Same person transfer</c>), on either side: the money stayed with the
/// owner. The Wallet only labels this category ("Entre minhas contas") and counts it; Mystats leaves it out;</item>
/// <item>money put in an investment from a bank account (<see cref="FinanceCategories.IsInvestment"/>): it is still the owner's.</item>
/// </list>
/// A refund on the card is money in and does not lower spending (the Wallet's spending queries only add outflows); it does
/// lower the open bill (<see cref="CardBillCycles"/>). Pending transactions count. The provider gets categories wrong, so use
/// <see cref="MoneyFlow"/>, which also compares the accounts with each other.
/// </summary>
public static class SpendingRules
{
    /// <summary>Whether a stored transaction of an account of <paramref name="accountKind"/> is spending, by its category.</summary>
    public static bool CountsAsSpending(FinanceTransactionDocument transaction, FinanceAccountKind accountKind)
    {
        if (transaction.Direction != FinanceTransactionDirection.Out || FinanceCategories.IsOwnTransfer(transaction.Category))
        {
            return false;
        }

        return accountKind == FinanceAccountKind.CreditCard
            || !(FinanceCategories.IsCardPayment(transaction.Category) || FinanceCategories.IsInvestment(transaction.Category));
    }

    /// <summary>
    /// Whether a stored transaction is income, by its category: money into an account that is not a card, other than an own
    /// transfer, a bill payment and money taken back out of an investment. Dividends and interest are income.
    /// </summary>
    public static bool CountsAsIncome(FinanceTransactionDocument transaction, FinanceAccountKind accountKind) =>
        transaction.Direction == FinanceTransactionDirection.In
        && accountKind != FinanceAccountKind.CreditCard
        && !FinanceCategories.IsOwnTransfer(transaction.Category)
        && !FinanceCategories.IsCardPayment(transaction.Category)
        && !FinanceCategories.IsInvestment(transaction.Category);
}

/// <summary>
/// The cycle of a credit card and its open bill, translated from the Wallet's <c>BillCycles</c> and
/// <c>BankingReadService.openBillDueIn</c>. Pluggy only delivers closed bills, so the bill being built is estimated from the
/// last closed one:
/// <list type="bullet">
/// <item>closing: the bank's closing date, or seven days before the due date when it sent none;</item>
/// <item>the open cycle starts the day after the last known closing and closes one calendar month after it (a month that is
/// shorter ends on its last day: the 31st becomes the 28th); the due date is a month after the last bill's;</item>
/// <item>closing dates are not moved off weekends: banks keep the day, and the Wallet does not shift it;</item>
/// <item>a purchase of the closing day itself goes to the open bill, unless the bank linked it to the closed one or the figures
/// show that it is there;</item>
/// <item>a bill whose status is <see cref="FinanceBillStatus.Open"/> is not a closed bill and is not used as the base.</item>
/// </list>
/// The total comes from <see cref="Forecast"/> (CardBillForecast.cs): the cycle's charges minus refunds, without bill
/// payments, plus the next installment of every plan on the last closed bill that has not posted yet. Only the cycle right
/// after the latest imported closed bill is estimated.
/// </summary>
internal static partial class CardBillCycles
{
    /// <summary>Without a closing date from the bank, brazilian cards usually close about a week before the due date.</summary>
    public const int DefaultDaysFromClosingToDue = 7;

    /// <summary>The closing date of a closed bill.</summary>
    public static DateOnly ClosingOf(FinanceBillDocument bill) =>
        string.IsNullOrEmpty(bill.ClosingDate) ? DayKey.Parse(bill.DueDate).AddDays(-DefaultDaysFromClosingToDue) : DayKey.Parse(bill.ClosingDate);

    /// <summary>The cycle after the last closed bill of a card, or <c>null</c> when the card has no closed bill to base it on.</summary>
    public static OpenCycle? OpenCycleAfter(IEnumerable<FinanceBillDocument> cardBills)
    {
        FinanceBillDocument? last = cardBills
            .Where(b => b.Status != FinanceBillStatus.Open)
            .OrderBy(b => b.DueDate, StringComparer.Ordinal)
            .LastOrDefault();
        if (last is null)
        {
            return null;
        }

        DateOnly lastClosing = ClosingOf(last);
        return new OpenCycle(lastClosing.AddDays(1), lastClosing.AddMonths(1), DayKey.Parse(last.DueDate).AddMonths(1));
    }

    /// <summary>The open bill of a cycle from the card's transactions (any other date or account is ignored).</summary>
    public static OpenCardBill BuildOpenBill(OpenCycle cycle, IEnumerable<FinanceTransactionDocument> cardTransactions)
    {
        string from = DayKey.ToText(cycle.Start);
        string to = DayKey.ToText(cycle.Closing);
        return Total(cycle, cardTransactions.Where(t => string.CompareOrdinal(t.Date, from) >= 0 && string.CompareOrdinal(t.Date, to) <= 0));
    }

    // Adds up rows already known to be of the open bill.
    private static OpenCardBill Total(OpenCycle cycle, IEnumerable<FinanceTransactionDocument> rows)
    {
        var charges = rows.Where(t => !FinanceCategories.IsCardPayment(t.Category)).ToList();
        return new OpenCardBill(
            DayKey.ToText(cycle.Start), DayKey.ToText(cycle.Closing), DayKey.ToText(cycle.Due), charges.Sum(Signed), charges.Count);
    }

    // A refund lowers the bill.
    private static decimal Signed(FinanceTransactionDocument t) => t.Direction == FinanceTransactionDirection.In ? -t.Amount : t.Amount;

    /// <summary>The next closed bill still to be paid: the earliest due date among the closed and overdue ones.</summary>
    public static FinanceBillDocument? NextUnpaid(IEnumerable<FinanceBillDocument> cardBills) => cardBills
        .Where(b => b.Status is FinanceBillStatus.Closed or FinanceBillStatus.Overdue)
        .OrderBy(b => b.DueDate, StringComparer.Ordinal)
        .FirstOrDefault();
}

/// <summary>The open cycle of a card: first day, estimated closing day and estimated due date.</summary>
/// <param name="Start">First day of the cycle.</param>
/// <param name="Closing">Estimated closing day.</param>
/// <param name="Due">Estimated due date.</param>
internal readonly record struct OpenCycle(DateOnly Start, DateOnly Closing, DateOnly Due);
