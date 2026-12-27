using System.Globalization;
using System.Text.RegularExpressions;

namespace Mystats.Core.Overview;

/// <summary>A checking account that can pay a bill.</summary>
/// <param name="AccountId">The provider's account id.</param>
/// <param name="Institution">Institution name.</param>
/// <param name="Balance">The balance read at the last collection.</param>
public sealed record CheckingAccount(string AccountId, string? Institution, decimal Balance);

/// <summary>The money of one bank in the wallet: its checking accounts added up.</summary>
/// <param name="Bank">The short name of the bank.</param>
/// <param name="Balance">The sum of the balances.</param>
public sealed record WalletAccount(string Bank, decimal Balance);

/// <summary>One credit card in the wallet and the bill it asks for.</summary>
/// <param name="AccountId">The provider's account id.</param>
/// <param name="Bank">The short name of the bank.</param>
/// <param name="Subtitle">What the card's name says besides the bank, or an empty text.</param>
/// <param name="Total">The bill to pay, or zero when there is none.</param>
/// <param name="DueDate">When it is due, <c>yyyy-MM-dd</c>; <c>null</c> when there is no bill.</param>
/// <param name="MinimumPayment">The minimum payment of a closed bill, when known.</param>
/// <param name="IsEstimate">Whether the bill is still open, so its total is an estimate.</param>
/// <param name="AvailableCredit">The limit still available, when the bank reports it.</param>
public sealed record WalletCard(
    string AccountId, string Bank, string Subtitle, decimal Total, string? DueDate, decimal? MinimumPayment, bool IsEstimate, decimal? AvailableCredit)
{
    /// <summary>Whether there is something to pay.</summary>
    public bool HasBill => Total > 0;

    /// <summary>
    /// Whether real money can pay it: only a closed bill. An open one still grows and its due date is a guess, so a payment
    /// would mark as paid what is not, or lose its bill when the real date comes.
    /// </summary>
    public bool IsClosed => HasBill && !IsEstimate;
}

/// <summary>What the wallet of the Finance page shows, from the overview already read. Pure rules, no clock and no database.</summary>
public static partial class WalletRules
{
    /// <summary>One card per credit card: its closed bill or, without one, the bill still being built.</summary>
    public static IReadOnlyList<WalletCard> Cards(FinanceOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        return overview.Cards.Select(card =>
        {
            string bank = BankName(card.Institution);
            string subtitle = Subtitle(card.Name, bank);
            if (card.NextBill is { Total: > 0 } next)
            {
                return new WalletCard(card.AccountId, bank, subtitle, next.Total, next.DueDate,
                    next.IsEstimate ? null : next.MinimumPayment, next.IsEstimate, card.AvailableCredit);
            }

            return card.OpenBill is { Total: > 0 } open
                ? new WalletCard(card.AccountId, bank, subtitle, open.Total, open.EstimatedDueDate, null, true, card.AvailableCredit)
                : new WalletCard(card.AccountId, bank, subtitle, 0m, null, null, false, card.AvailableCredit);
        }).ToList();
    }

    /// <summary>The checking accounts added up by bank, the fullest first.</summary>
    public static IReadOnlyList<WalletAccount> Accounts(FinanceOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        return overview.CheckingAccounts
            .GroupBy(a => BankName(a.Institution), StringComparer.OrdinalIgnoreCase)
            .Select(g => new WalletAccount(g.Key, g.Sum(a => a.Balance)))
            .OrderByDescending(a => a.Balance).ThenBy(a => a.Bank, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// The order of the cards, from the front of the wallet to the back: the bills to pay by due date, then the cards without a
    /// bill, then the paid ones by the moment they were paid.
    /// </summary>
    /// <param name="cards">The cards.</param>
    /// <param name="paidAt">When each paid card was paid, by account id.</param>
    public static IReadOnlyList<WalletCard> Order(IReadOnlyList<WalletCard> cards, IReadOnlyDictionary<string, DateTimeOffset> paidAt)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(paidAt);
        return
        [
            .. cards.Where(c => c.HasBill && !paidAt.ContainsKey(c.AccountId)).OrderBy(c => c.DueDate, StringComparer.Ordinal),
            .. cards.Where(c => !c.HasBill),
            .. cards.Where(c => c.HasBill && paidAt.ContainsKey(c.AccountId)).OrderBy(c => paidAt[c.AccountId]),
        ];
    }

    /// <summary>The bank's name without the legal ending ("Banco Exemplo S.A." is "Banco Exemplo").</summary>
    public static string BankName(string? institution)
    {
        string name = LegalEnding().Replace((institution ?? string.Empty).Trim(), string.Empty);
        return name.Length == 0 ? "Banco" : name;
    }

    /// <summary>What a card's name says besides "cartão" and the bank, with capital initials ("CARTÃO EXEMPLO GOLD" of Exemplo is "Gold").</summary>
    public static string Subtitle(string? cardName, string bank)
    {
        ArgumentException.ThrowIfNullOrEmpty(bank);
        string text = CardWord().Replace(cardName ?? string.Empty, string.Empty, 1);
        int at = CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, bank, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace, out int length);
        if (at >= 0)
        {
            text = text.Remove(at, length);
        }

        text = Spaces().Replace(text, " ").Trim();
        return CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(text.ToLowerInvariant());
    }

    [GeneratedRegex(@"\s+(investimentos|unibanco|s\.?a\.?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LegalEnding();

    [GeneratedRegex("cart[aã]o", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CardWord();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
