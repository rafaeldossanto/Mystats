using Mystats.Data.Documents;

namespace Mystats.Sources.Sites.Sales;

/// <summary>
/// Turns the movements of one day into <see cref="SiteSalesAmount"/>s. What counts, by reporting category: payments, what went
/// back to customers, Stripe's adjustments and its fees. Everything else only moves money that was already counted, or lends it
/// (payouts to the bank, top-ups, transfers, reserves, advances), and is left out.
/// </summary>
internal static class SalesBook
{
    // https://docs.stripe.com/currencies: these have no cents. ISK and UGX have none either, but the API gives them with two digits.
    private static readonly HashSet<string> WithoutCents = new(StringComparer.Ordinal)
    {
        "BIF", "CLP", "DJF", "GNF", "JPY", "KMF", "KRW", "MGA", "PYG", "RWF", "VND", "VUV", "XAF", "XOF", "XPF",
    };

    private static readonly HashSet<string> WithThousandths = new(StringComparer.Ordinal) { "BHD", "JOD", "KWD", "OMR", "TND" };

    private enum Entry
    {
        None,
        Sale,
        Refund,
        Fee,
    }

    /// <summary>The amounts of a day, one line per currency that had movement.</summary>
    public static IReadOnlyList<SiteSalesAmount> Close(IEnumerable<StripeTransaction> transactions) => transactions
        .Select(t => (Kind: KindOf(t.Category), Transaction: t))
        .Where(t => t.Kind != Entry.None)
        .GroupBy(t => t.Transaction.Currency.ToUpperInvariant(), StringComparer.Ordinal)
        .OrderBy(currency => currency.Key, StringComparer.Ordinal)
        .Select(currency =>
        {
            decimal unit = WithoutCents.Contains(currency.Key) ? 1m : WithThousandths.Contains(currency.Key) ? 1000m : 100m;
            decimal gross = Sum(currency.Where(t => t.Kind == Entry.Sale), t => t.Amount) / unit;
            decimal refunds = -Sum(currency.Where(t => t.Kind == Entry.Refund), t => t.Amount) / unit;
            decimal fees = (Sum(currency, t => t.Fee) - Sum(currency.Where(t => t.Kind == Entry.Fee), t => t.Amount)) / unit;
            return new SiteSalesAmount
            {
                Currency = currency.Key,
                Gross = gross,
                Refunds = refunds,
                Fees = fees,
                Net = gross - refunds - fees,
                Count = currency.Count(t => t.Transaction.Category is "charge") - currency.Count(t => t.Transaction.Category is "charge_failure"),
            };
        })
        .ToList();

    // A bank debit can fail days after the payment: "charge_failure" takes it back.
    private static Entry KindOf(string category) => category switch
    {
        "charge" or "charge_failure" or "partial_capture_reversal" => Entry.Sale,
        "refund" or "refund_failure" or "dispute" or "dispute_reversal" or "other_adjustment" => Entry.Refund,
        "fee" or "tax" or "network_cost" => Entry.Fee,
        _ => Entry.None,
    };

    private static decimal Sum(IEnumerable<(Entry Kind, StripeTransaction Transaction)> transactions, Func<StripeTransaction, long> value) =>
        transactions.Sum(t => (decimal)value(t.Transaction));
}
