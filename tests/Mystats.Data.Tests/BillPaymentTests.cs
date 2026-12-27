using Mystats.Core.Payments;
using Mystats.Data.Repositories;
using Mystats.Data.Tests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Mystats.Data.Tests;

public class BillPaymentTests(MongoFixture mongo)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static BillPayment Payment(string reference, PaymentState state = PaymentState.Sending, string due = "2026-03-25", bool isTest = false) =>
        new("card-1", due, reference, isTest, PaymentMethod.Pix, 412.50m, state, null, TestHost.Now, TestHost.Now);

    [Fact]
    public async Task A_payment_comes_back_as_it_was_written()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        var store = new BillPaymentRepository(host.Database);
        BillPayment sent = Payment("ref-1");

        Assert.True(await store.TryStartAsync(sent, Ct));
        BillPayment paid = sent with { State = PaymentState.Paid, ProviderId = "pix-1", UpdatedAt = TestHost.Now.AddMinutes(1) };
        await store.SaveAsync(paid, Ct);

        Assert.Equal([paid], await store.GetAllAsync(Ct));
        BsonDocument stored = await host.Database.Collection<BsonDocument>(CollectionNames.FinancePayments).Find(FilterDefinition<BsonDocument>.Empty).SingleAsync(Ct);
        Assert.Equal(("Paid", BsonType.Decimal128), (stored["state"].AsString, stored["amount"].BsonType));
    }

    [Theory]
    [InlineData(PaymentState.Sending, false)]
    [InlineData(PaymentState.Processing, false)]
    [InlineData(PaymentState.NeedsApproval, false)]
    [InlineData(PaymentState.Unknown, false)]
    [InlineData(PaymentState.Paid, false)]
    [InlineData(PaymentState.Failed, true)]
    [InlineData(PaymentState.Cancelled, true)]
    [InlineData(PaymentState.Refunded, true)]
    public async Task A_bill_takes_another_payment_only_when_the_first_took_no_money(PaymentState first, bool allowed)
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        var store = new BillPaymentRepository(host.Database);
        await store.TryStartAsync(Payment("ref-1", first), Ct);

        Assert.Equal(allowed, first is not PaymentState.Paid && Payment("ref-1", first).AllowsAnother);
        Assert.Equal(allowed, await store.TryStartAsync(Payment("ref-2"), Ct));

        Assert.Equal(allowed ? "ref-2" : "ref-1", Assert.Single(await store.GetAllAsync(Ct)).Reference);
        Assert.True(await store.TryStartAsync(Payment("ref-3", due: "2026-04-25"), Ct));
        Assert.True(await store.TryStartAsync(Payment("ref-4", isTest: true), Ct));
    }

    [Fact]
    public async Task Of_many_at_the_same_time_one_starts()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        var store = new BillPaymentRepository(host.Database);

        bool[] started = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => store.TryStartAsync(Payment($"ref-{i}"), Ct)));

        Assert.Single(started, s => s);
        Assert.Single(await store.GetAllAsync(Ct));
    }

    [Fact]
    public async Task A_late_answer_does_not_write_over_a_newer_payment()
    {
        await using TestHost host = await new TestHost(mongo).InitializedAsync();
        var store = new BillPaymentRepository(host.Database);
        await store.TryStartAsync(Payment("ref-1", PaymentState.Failed), Ct);
        await store.TryStartAsync(Payment("ref-2"), Ct);

        await store.SaveAsync(Payment("ref-1", PaymentState.Paid), Ct);

        Assert.Equal(("ref-2", PaymentState.Sending), (await store.GetAllAsync(Ct)).Select(p => (p.Reference, p.State)).Single());
    }
}
