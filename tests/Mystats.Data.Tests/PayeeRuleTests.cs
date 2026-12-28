using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;
using Mystats.Data.Tests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Mystats.Data.Tests;

public class PayeeRuleTests(MongoFixture mongo)
{
    private const string Provider = "PIX PROVEDOR EXEMPLO";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FinanceTransactionData Tx(
        string id, string date, decimal amount, string? category, string description, string account = "checking",
        FinanceTransactionDirection direction = FinanceTransactionDirection.Out) => new()
    {
        ProviderId = id,
        AccountId = account,
        Date = date,
        Amount = amount,
        Direction = direction,
        Description = description,
        Category = category,
    };

    private static FinanceAccountDocument Account(string id, FinanceAccountKind kind) => new() { ProviderId = id, ItemId = "item-1", Name = id, Kind = kind };

    [Fact]
    public async Task A_payee_has_one_rule_stored_without_its_name()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        await host.PayeeRules.SaveAsync(new PayeeRule(Provider + " 14/01", "Internet", false), Ct);
        await host.PayeeRules.SaveAsync(new PayeeRule("Assinatura Exemplo", null, true), Ct);
        await host.PayeeRules.SaveAsync(new PayeeRule(Provider + " 14/02", "Telecommunications", true), Ct);

        IReadOnlyList<PayeeRule> rules = await host.PayeeRules.GetAllAsync(Ct);

        Assert.Equal([new PayeeRule("Assinatura Exemplo", null, true), new PayeeRule(Provider + " 14/02", "Telecommunications", true)], rules);
        List<BsonDocument> stored = await host.Database.Collection<BsonDocument>(CollectionNames.FinancePayeeRules)
            .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(Ct);
        Assert.Equal(2, stored.Count);
        Assert.All(stored, d =>
        {
            Assert.StartsWith("v1:", d["payeeCipher"].AsString);
            Assert.DoesNotContain("exemplo", d.ToJson(), StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task What_the_owner_calls_a_subscription_is_kept_and_encrypted()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        var named = new PayeeRule(Provider, null, false, true, "Internet do Exemplo");
        var refused = new PayeeRule("CLUBE EXEMPLO", null, false, false);
        await host.PayeeRules.SaveAsync(named, Ct);
        await host.PayeeRules.SaveAsync(refused, Ct);

        Assert.Equal([refused, named], (await host.PayeeRules.GetAllAsync(Ct)).OrderBy(r => r.Payee, StringComparer.Ordinal));
        List<BsonDocument> stored = await host.Database.Collection<BsonDocument>(CollectionNames.FinancePayeeRules)
            .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(Ct);
        Assert.All(stored, d => Assert.DoesNotContain("exemplo", d.ToJson(), StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("v1:", stored.Single(d => d["subscription"].AsBoolean)["nameCipher"].AsString);
    }

    [Fact]
    public async Task A_rule_that_says_nothing_or_is_removed_is_gone()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        await host.PayeeRules.SaveAsync(new PayeeRule(Provider, "Internet", false), Ct);
        await host.PayeeRules.SaveAsync(new PayeeRule(Provider, null, false), Ct);
        Assert.Empty(await host.PayeeRules.GetAllAsync(Ct));

        await host.PayeeRules.SaveAsync(new PayeeRule(Provider, null, true), Ct);
        Assert.True(await host.PayeeRules.RemoveAsync(Provider.ToLowerInvariant() + " 99", Ct));
        Assert.False(await host.PayeeRules.RemoveAsync(Provider, Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => host.PayeeRules.SaveAsync(new PayeeRule("123", "Internet", false), Ct));
    }

    [Fact]
    public async Task The_overview_and_the_payees_use_the_category_of_the_owner_and_the_stored_one_stays()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync(); // today is 2026-03-20
        await host.Accounts.UpsertAsync([Account("checking", FinanceAccountKind.Checking)], Ct);
        await host.Transactions.UpsertAsync(
        [
            Tx("feb", "2026-02-10", 99m, "Online bet", Provider + " 10/02"),
            Tx("mar", "2026-03-10", 99.5m, "Online bet", Provider + " 10/03"),
            Tx("market", "2026-03-11", 50m, "Groceries", "MERCADO EXEMPLO"),
        ], Ct);
        await host.Payees.SaveAsync(new PayeeRule(Provider, "Internet", false), Ct);

        FinanceOverview overview = await host.FinanceQuery.GetAsync(Ct);
        PayeeRuleBook book = await host.Payees.GetAsync(Ct);

        Assert.Equal([new CategorySpending("Internet", 99.5m, 99m), new CategorySpending("Groceries", 50m, 0m)], overview.SpendingByCategory);
        Assert.Equal(
        [
            new PayeeOption("MERCADO EXEMPLO", "Groceries", "2026-03-11", 50m),
            new PayeeOption(Provider + " 10/03", "Internet", "2026-03-10", 99.5m),
        ], book.Payees);
        Assert.Equal("Online bet", (await host.Transactions.GetDocumentsAsync("2026-03-10", "2026-03-10", Ct)).Single().Category);
    }

    [Fact]
    public async Task Money_that_only_moved_is_not_spending_in_the_overview_nor_in_the_calendar()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync(); // today is 2026-03-20
        await host.Accounts.UpsertAsync(
            [Account("checking", FinanceAccountKind.Checking), Account("other", FinanceAccountKind.Checking), Account("card", FinanceAccountKind.CreditCard)], Ct);
        await host.Transactions.UpsertAsync(
        [
            Tx("purchase", "2026-03-05", 200m, "Shopping", "LOJA EXEMPLO", "card"),
            // The bill, paid on the last day of February and seen by the card in March, in a category that does not say so.
            Tx("bill-out", "2026-02-28", 640m, "Transfers", "PAGAMENTO EXEMPLO"),
            Tx("bill-in", "2026-03-01", 640m, "Credit card payment", "PAGAMENTO EXEMPLO", "card", FinanceTransactionDirection.In),
            Tx("pix-out", "2026-03-06", 720m, "Groceries", "PIX ANA EXEMPLO"),
            Tx("pix-in", "2026-03-06", 720m, "Same person transfer", "PIX ANA EXEMPLO", "other", FinanceTransactionDirection.In),
            Tx("apply", "2026-03-07", 1500m, "Investments", "APLICACAO EXEMPLO"),
        ], Ct);

        FinanceOverview overview = await host.FinanceQuery.GetAsync(Ct);
        ActivityOverview activity = await host.ActivityQuery.GetAsync(Ct);

        Assert.Equal(new SpendingComparison(200m, 0m), overview.MonthSpending);
        Assert.Equal(200m, activity.Spending.Sum(d => d.Value));
    }

    [Fact]
    public async Task A_purchase_on_the_closing_day_shows_in_the_open_bill_and_in_the_upcoming_ones()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync(); // today is 2026-03-20
        await host.Accounts.UpsertAsync([Account("card", FinanceAccountKind.CreditCard) with { Balance = 507.25m }], Ct);
        await host.Bills.UpsertAsync(
        [
            new FinanceBillDocument { ProviderId = "feb", AccountId = "card", DueDate = "2026-02-25", ClosingDate = "2026-02-18", Total = 600m, Status = FinanceBillStatus.Paid },
            new FinanceBillDocument { ProviderId = "mar", AccountId = "card", DueDate = "2026-03-25", ClosingDate = "2026-03-18", Total = 500m, Status = FinanceBillStatus.Closed },
        ], Ct);
        await host.Transactions.UpsertAsync(
        [
            Tx("in-the-bill", "2026-03-10", 450m, "Shopping", "LOJA EXEMPLO", "card"),
            Tx("on-the-day", "2026-03-18", 7.25m, "Shopping", "LOJA EXEMPLO", "card"),
        ], Ct);

        FinanceOverview overview = await host.FinanceQuery.GetAsync(Ct);

        Assert.Equal(7.25m, Assert.Single(overview.Cards).OpenBill!.Total);
        Assert.Equal([500m, 7.25m], overview.UpcomingBills.Select(b => b.Total));
    }
}
