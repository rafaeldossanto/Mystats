using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Overview;
using Mystats.Data.Repositories;
using Microsoft.Extensions.Time.Testing;

namespace Mystats.Tests.Finance;

public sealed class SubscriptionQueryTests
{
    // The payee is what comes before the "#" of the id: the fake repository "decrypts" it from there.
    private static FinanceTransactionDocument Out(string payee, string day, decimal amount, string category, CardTransactionInfo? card = null) => new()
    {
        ProviderId = $"{payee}#{day}", AccountId = "card", Date = day, Amount = amount, Direction = FinanceTransactionDirection.Out, Category = category, Card = card,
    };

    private static async Task<IReadOnlyList<string>> NamesAsync(PayeeRule[] rules, params FinanceTransactionDocument[] rows)
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero));
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        var transactions = new Transactions(rows);
        var accounts = new Accounts();
        var payees = new Rules(rules);
        SubscriptionOverview found = await new SubscriptionQuery(
            transactions, accounts, payees, new PayeeCategories(payees, transactions, accounts, time), time).GetAsync(TestContext.Current.CancellationToken);
        Assert.Equal("2026-12-17", found.Today);
        return found.Items.Select(s => s.Name).ToList();
    }

    [Fact]
    public async Task A_charge_that_comes_back_every_month_is_a_subscription() =>
        Assert.Equal(["Netflix"], await NamesAsync([],
            Out("NETFLIX.COM", "2026-10-05", 44.90m, "Digital services"),
            Out("NETFLIX.COM", "2026-11-05", 44.90m, "Digital services"),
            Out("NETFLIX.COM", "2026-12-05", 44.90m, "Digital services")));

    [Fact]
    public async Task A_purchase_in_installments_is_not()
    {
        static CardTransactionInfo Part(int n) => new(null, null, n, 10, false);
        Assert.Empty(await NamesAsync([],
            Out("NETFLIX.COM", "2026-10-05", 44.90m, "Digital services", Part(1)),
            Out("NETFLIX.COM", "2026-11-05", 44.90m, "Digital services", Part(2)),
            Out("NETFLIX.COM", "2026-12-05", 44.90m, "Digital services", Part(3))));
    }

    [Fact]
    public async Task Paying_the_card_bill_is_not()
    {
        static FinanceTransactionDocument Pay(string day) => Out("NETFLIX.COM", day, 44.90m, "Credit card payment") with { AccountId = "bank" };
        Assert.Empty(await NamesAsync([], Pay("2026-10-05"), Pay("2026-11-05"), Pay("2026-12-05")));
    }

    [Fact]
    public async Task One_charge_a_year_counts_when_the_owner_says_so()
    {
        FinanceTransactionDocument once = Out("Clube Exemplo", "2026-03-10", 240m, "Digital services");
        Assert.Empty(await NamesAsync([], once));
        Assert.Equal(["Clube Exemplo"], await NamesAsync([new PayeeRule("Clube Exemplo", null, true)], once));
    }

    private sealed class Transactions(FinanceTransactionDocument[] rows) : IFinanceTransactionRepository
    {
        public Task<IReadOnlyList<FinanceTransactionDocument>> GetDocumentsAsync(string fromDay, string toDay, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FinanceTransactionDocument>>(
                rows.Where(r => string.CompareOrdinal(r.Date, fromDay) >= 0 && string.CompareOrdinal(r.Date, toDay) <= 0).ToList());

        public string? ReadPayee(FinanceTransactionDocument document) => document.ProviderId.Split('#')[0];

        public Task<int> UpsertAsync(IReadOnlyCollection<FinanceTransactionData> transactions, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<FinanceTransactionDocument>> GetOutflowsAsync(string fromDay, string toDay, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<FinanceTransactionData>> GetRangeAsync(string fromDay, string toDay, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<long> DeleteMissingAsync(string accountId, string fromDay, string toDay, IReadOnlyCollection<string> keepProviderIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public FinanceTransactionData Decrypt(FinanceTransactionDocument document) => throw new NotSupportedException();
    }

    private sealed class Accounts : IFinanceAccountRepository
    {
        public Task<IReadOnlyList<FinanceAccountDocument>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FinanceAccountDocument>>([new() { ProviderId = "card", Kind = FinanceAccountKind.CreditCard }, new() { ProviderId = "bank", Kind = FinanceAccountKind.Checking }]);

        public Task<int> UpsertAsync(IReadOnlyCollection<FinanceAccountDocument> accounts, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Rules(PayeeRule[] rules) : IPayeeRuleRepository
    {
        public Task<IReadOnlyList<PayeeRule>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PayeeRule>>(rules);

        public Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
