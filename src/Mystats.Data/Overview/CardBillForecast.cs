using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Data.Documents;

namespace Mystats.Data.Overview;

internal static partial class CardBillCycles
{
    // The last closed statement supplies the active plans. Transactions already linked to older bills
    // remain there even if their posting date falls on the other side of the estimated closing day.
    internal static OpenCardBill Forecast(
        OpenCycle cycle, FinanceAccountDocument card, IReadOnlyList<FinanceBillDocument> bills,
        IEnumerable<FinanceTransactionDocument> transactions, TimeProvider time)
    {
        DateOnly today = DayKey.Parse(DayKey.Today(time));
        string through = DayKey.ToText(today < cycle.Closing ? today : cycle.Closing);
        string start = DayKey.ToText(cycle.Start);
        var closed = bills.Where(b => b.Status != FinanceBillStatus.Open)
            .OrderByDescending(b => b.DueDate, StringComparer.Ordinal).ToList();
        FinanceBillDocument last = closed[0];
        var closedIds = closed.Select(b => b.ProviderId).ToHashSet(StringComparer.Ordinal);
        string previousStart = DayKey.ToText((closed.Count > 1
            ? ClosingOf(closed[1]) : ClosingOf(last).AddMonths(-1)).AddDays(1));

        var previous = new List<FinanceTransactionDocument>();
        var current = new List<FinanceTransactionDocument>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        decimal paid = 0m;
        foreach (FinanceTransactionDocument t in transactions)
        {
            if (t.AccountId != card.ProviderId || string.CompareOrdinal(t.Date, through) > 0
                || (t.ProviderId.Length > 0 && !seen.Add(t.ProviderId)))
            {
                continue;
            }

            bool inCycle = string.CompareOrdinal(t.Date, start) >= 0;
            string? link = t.Card?.BillId;
            if (string.IsNullOrEmpty(link)
                ? !inCycle && string.CompareOrdinal(t.Date, previousStart) >= 0
                : link == last.ProviderId)
            {
                if (IsInstallment(t))
                {
                    previous.Add(t);
                }

                continue;
            }

            if (!inCycle || (link is not null && closedIds.Contains(link)))
            {
                continue;
            }

            if (IsPayment(t, last))
            {
                if (t.Direction == FinanceTransactionDirection.In)
                {
                    paid += t.Amount;
                }

                continue;
            }

            current.Add(t);
        }

        OpenCardBill detail = BuildOpenBill(cycle, current);
        var posted = current.Where(IsInstallment).ToList();
        decimal projected = 0m;
        var later = new SortedDictionary<int, decimal>();
        foreach (FinanceTransactionDocument t in posted)
        {
            AddRemaining(later, t, 0);
        }

        bool incomplete = false;
        foreach (FinanceTransactionDocument prior in previous)
        {
            CardTransactionInfo plan = prior.Card!;
            if (plan.InstallmentNumber == plan.TotalInstallments)
            {
                continue;
            }

            // Match each new installment at most once. Two purchases may share a day and term.
            var matches = posted.Where(t => t.Card!.InstallmentNumber == plan.InstallmentNumber + 1
                && t.Card.TotalInstallments == plan.TotalInstallments
                && (plan.PurchaseDate is not null && t.Card.PurchaseDate is not null
                    ? plan.PurchaseDate == t.Card.PurchaseDate
                    : t.Amount == prior.Amount))
                .OrderBy(t => Math.Abs(t.Amount - prior.Amount));
            if (matches.FirstOrDefault() is { } match)
            {
                posted.Remove(match);
                continue;
            }

            // Do not add a second charge when the new posting could be missing its sequence fields.
            if (current.Any(t => t.Direction == FinanceTransactionDirection.Out && !IsInstallment(t)
                && t.Card?.PurchaseDate is not null && t.Card.PurchaseDate == plan.PurchaseDate))
            {
                incomplete = true;
                continue;
            }

            projected += prior.Amount;
            AddRemaining(later, prior, 1);
        }

        decimal laterTotal = later.Values.Sum();
        decimal itemized = detail.Total + projected;
        DateTimeOffset now = time.GetUtcNow();
        bool outdated = card.CardSourceAt is not { } source || source > now || now - source > TimeSpan.FromDays(2)
            || card.UpdatedAt > now || now - card.UpdatedAt > TimeSpan.FromDays(2)
            || today < cycle.Start || today > cycle.Closing;
        // A card balance may also include overdue debt, an unpaid statement or a different currency.
        // Only trust it when the issuer independently confirms the same amount of committed credit.
        bool useBalance = !outdated && !incomplete && card.Currency == "BRL"
            && card.CreditLimit is > 0 && card.AvailableCredit is >= 0
            && card.CreditLimit - card.AvailableCredit == card.Balance
            && card.Balance >= laterTotal && card.Balance - laterTotal >= itemized && itemized >= 0
            && bills.All(b => b.Status == FinanceBillStatus.Paid)
            && (last.Total <= 0 || paid == last.Total)
            && current.All(t => t.Card is not null);
        decimal total = useBalance ? card.Balance - laterTotal : itemized;
        return detail with
        {
            Total = total,
            Forecast = new BillForecast(detail.Total, projected, laterTotal, useBalance, total - itemized,
                outdated || incomplete, card.CardSourceAt is { } at ? DayKey.Of(at, time) : null)
            {
                LaterInstallmentsByMonth = later
                    .Select(m => new InstallmentMonth(DayKey.ToText(cycle.Due.AddMonths(m.Key))[..7], m.Value)).ToList(),
            },
        };
    }

    private static bool IsInstallment(FinanceTransactionDocument t) =>
        t.Direction == FinanceTransactionDirection.Out && t.Card is { InstallmentNumber: > 0, TotalInstallments: > 1 } plan
        && plan.InstallmentNumber <= plan.TotalInstallments;

    // One installment per bill after the open one, keyed by how many months after it the bill is due.
    private static void AddRemaining(SortedDictionary<int, decimal> later, FinanceTransactionDocument t, int projected)
    {
        int remaining = t.Card!.TotalInstallments!.Value - t.Card.InstallmentNumber!.Value - projected;
        for (int month = 1; month <= remaining; month++)
        {
            later[month] = later.GetValueOrDefault(month) + t.Amount;
        }
    }

    private static bool IsPayment(FinanceTransactionDocument t, FinanceBillDocument last) =>
        FinanceCategories.IsCardPayment(t.Category)
        || (t.Direction == FinanceTransactionDirection.In && t.Card?.PaymentHint == true
            && (t.Amount == last.Total || last.Payments?.Any(p => p.Date == t.Date && p.Amount == t.Amount) == true));
}
