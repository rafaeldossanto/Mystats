using System.Text.Json;
using Mystats.Core.Overview;
using Mystats.Tests.App;

namespace Mystats.Tests.Overview;

public class WalletRulesTests
{
    private static readonly IReadOnlyDictionary<string, DateTimeOffset> NothingPaid = new Dictionary<string, DateTimeOffset>();

    private static CardOverview Card(OpenCardBill? open = null, UpcomingBill? next = null) =>
        new("card", "Banco Exemplo", "Cartão", 1000m, 400m, 600m, open, next);

    private static WalletCard Only(CardOverview card) =>
        Assert.Single(WalletRules.Cards(Samples.EmptyFinance() with { Cards = [card] }));

    [Fact]
    public void A_closed_bill_comes_before_the_one_still_open()
    {
        var open = new OpenCardBill("2026-12-01", "2026-12-28", "2027-01-05", 80m, 2);
        var next = new UpcomingBill("b", "Banco Exemplo", "Cartão", "2026-12-08", "2026-12-01", 500m, 50m);

        WalletCard card = Only(Card(open, next));

        Assert.Equal((500m, "2026-12-08", 50m, false), (card.Total, card.DueDate, card.MinimumPayment, card.IsEstimate));
    }

    [Fact]
    public void Without_a_closed_bill_the_open_one_is_shown_as_an_estimate()
    {
        var open = new OpenCardBill("2026-12-01", "2026-12-28", "2027-01-05", 80m, 2);
        var settled = new UpcomingBill("b", "Banco Exemplo", "Cartão", "2026-12-08", "2026-12-01", 0m, null);

        WalletCard card = Only(Card(open, settled));

        Assert.Equal((80m, "2027-01-05", null, true), (card.Total, card.DueDate, card.MinimumPayment, card.IsEstimate));
    }

    [Fact]
    public void An_estimated_bill_has_no_minimum_payment()
    {
        var next = new UpcomingBill("b", "Banco Exemplo", "Cartão", "2026-12-08", "2026-12-01", 500m, 50m) { IsEstimate = true };

        Assert.Equal((null, true), (Only(Card(next: next)).MinimumPayment, Only(Card(next: next)).IsEstimate));
    }

    [Fact]
    public void A_card_without_a_bill_keeps_its_free_limit()
    {
        WalletCard card = Only(Card());

        Assert.False(card.HasBill);
        Assert.Null(card.DueDate);
        Assert.Equal(400m, card.AvailableCredit);
    }

    [Theory]
    [InlineData("Banco Exemplo S.A.", "Banco Exemplo")]
    [InlineData("Exemplo SA", "Exemplo")]
    [InlineData("Exemplo Investimentos", "Exemplo")]
    [InlineData("Itaú Unibanco", "Itaú")]
    [InlineData("  ", "Banco")]
    [InlineData(null, "Banco")]
    public void A_bank_goes_by_its_short_name(string? institution, string expected) =>
        Assert.Equal(expected, WalletRules.BankName(institution));

    [Theory]
    [InlineData("CARTÃO EXEMPLO GOLD", "Exemplo", "Gold")]
    [InlineData("Cartão Exemplo Visa Infinite", "Exemplo", "Visa Infinite")]
    [InlineData("platinum", "Exemplo", "Platinum")]
    [InlineData("ITAU CLICK", "Itaú", "Click")]
    [InlineData("Cartão", "Exemplo", "")]
    [InlineData(null, "Exemplo", "")]
    public void A_card_says_only_what_the_bank_does_not(string? name, string bank, string expected) =>
        Assert.Equal(expected, WalletRules.Subtitle(name, bank));

    [Fact]
    public void Accounts_of_one_bank_are_added_up_and_the_fullest_comes_first()
    {
        FinanceOverview overview = Samples.EmptyFinance() with
        {
            CheckingAccounts =
            [
                new CheckingAccount("a", "Banco Um", 100m),
                new CheckingAccount("b", "Banco Dois S.A.", 90m),
                new CheckingAccount("c", "banco dois", 60m),
            ],
        };

        Assert.Equal([new WalletAccount("Banco Dois", 150m), new WalletAccount("Banco Um", 100m)], WalletRules.Accounts(overview));
    }

    [Fact]
    public void Bills_come_by_due_date_then_the_empty_cards_then_the_paid_ones()
    {
        IReadOnlyList<WalletCard> cards = WalletRules.Cards(Samples.Finance());

        Assert.Equal(["card-soon", "card-late", "card-open", "card-empty"], WalletRules.Order(cards, NothingPaid).Select(c => c.AccountId));

        var paid = new Dictionary<string, DateTimeOffset>
        {
            ["card-soon"] = DateTimeOffset.UnixEpoch.AddMinutes(2),
            ["card-open"] = DateTimeOffset.UnixEpoch.AddMinutes(1),
        };
        Assert.Equal(["card-late", "card-empty", "card-open", "card-soon"], WalletRules.Order(cards, paid).Select(c => c.AccountId));
    }

    // The MCP server writes this record as it is, and accounts have a permission of their own there.
    [Fact]
    public void The_accounts_stay_out_of_the_json_of_the_overview() =>
        Assert.DoesNotContain("checking", JsonSerializer.Serialize(Samples.Finance()), StringComparison.OrdinalIgnoreCase);
}
