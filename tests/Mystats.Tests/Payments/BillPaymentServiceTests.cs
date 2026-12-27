using Mystats.Core.Config;
using Mystats.Core.Payments;
using Mystats.Tests.App;
using Mystats.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Mystats.Tests.Payments;

public class BillPaymentServiceTests
{
    private const string Card = "card-soon";
    private const string Due = "2026-12-04";

    private readonly FakePayer _payer = new();
    private readonly FakePaymentStore _store = new();
    private readonly FakeSettingsStore _settings = new(null);
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BillPaymentService Service() => new(_payer, _store, _settings, _time);

    private PaymentQuote Quote() => _payer.Quote(new PaymentCode(PaymentMethod.Pix, SampleCodes.Pix));

    [Fact]
    public async Task It_is_written_down_before_it_is_sent_and_again_with_the_answer()
    {
        PaymentState? during = null;
        _payer.Pay = _ =>
        {
            during = _store.Stored.Values.Single().State;
            return new PaymentUpdate("pix-1", PaymentState.Processing, 412.50m, null);
        };

        BillPayment payment = await Service().PayAsync(Card, Due, Quote(), 412.50m);

        Assert.Equal(PaymentState.Sending, during);
        Assert.Equal((PaymentState.Processing, "pix-1", 412.50m), (payment.State, payment.ProviderId, payment.Amount));
        Assert.Equal(payment, _store.Stored.Values.Single());
        PaymentOrder order = Assert.Single(_payer.Orders);
        Assert.Equal((412.50m, false, payment.Reference), (order.Amount, order.IsOpenAmount, order.Reference));
    }

    [Theory]
    [InlineData(PaymentState.Processing)]
    [InlineData(PaymentState.NeedsApproval)]
    [InlineData(PaymentState.Paid)]
    public async Task A_bill_with_a_payment_accepts_no_other(PaymentState state)
    {
        _payer.Pay = _ => new PaymentUpdate("pix-1", state, null, null);
        BillPaymentService service = Service();
        await service.PayAsync(Card, Due, Quote(), 412.50m);

        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));

        Assert.Single(_payer.Orders);
        await service.PayAsync(Card, "2027-01-04", Quote(), 412.50m);
        Assert.Equal(2, _payer.Orders.Count);
    }

    [Fact]
    public async Task A_refusal_says_why_and_lets_the_owner_try_again()
    {
        _payer.Pay = _ => throw new PaymentException("Saldo insuficiente.");
        BillPaymentService service = Service();

        PaymentException refused = await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));
        Assert.Equal("Saldo insuficiente.", refused.Message);
        Assert.Equal(PaymentState.Failed, _store.Stored.Values.Single().State);

        _payer.Pay = _ => new PaymentUpdate("pix-2", PaymentState.Failed, null, "Conta encerrada");
        refused = await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));
        Assert.Contains("Conta encerrada", refused.Message, StringComparison.Ordinal);

        _payer.Pay = _ => new PaymentUpdate("pix-3", PaymentState.Paid, null, null);
        Assert.Equal(PaymentState.Paid, (await service.PayAsync(Card, Due, Quote(), 412.50m)).State);
    }

    public static TheoryData<Exception> NoAnswer => [new PaymentException("Sem resposta.", PaymentProblem.Uncertain), new InvalidOperationException("?")];

    [Theory]
    [MemberData(nameof(NoAnswer), DisableDiscoveryEnumeration = true)]
    public async Task An_answer_that_did_not_come_is_never_not_paid(Exception failure)
    {
        _payer.Pay = _ => throw failure;
        BillPaymentService service = Service();

        BillPayment payment = await service.PayAsync(Card, Due, Quote(), 412.50m);

        Assert.Equal((PaymentState.Unknown, null), (payment.State, payment.ProviderId));
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));
        Assert.Single(_payer.Orders);

        // Not found: still unknown until the owner says so.
        Assert.Equal(PaymentState.Unknown, (await service.CheckAsync(payment, Ct)).State);
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));

        // Found by the reference sent along.
        _payer.Find = reference => reference == payment.Reference ? new PaymentUpdate("pix-9", PaymentState.Paid, null, null) : null;
        BillPayment found = await service.CheckAsync(payment, Ct);
        Assert.Equal((PaymentState.Paid, "pix-9"), (found.State, found.ProviderId));
    }

    [Fact]
    public async Task Only_a_payment_the_provider_does_not_know_can_be_released()
    {
        _payer.Pay = _ => throw new PaymentException("Sem resposta.", PaymentProblem.Uncertain);
        BillPaymentService service = Service();
        BillPayment lost = await service.PayAsync(Card, Due, Quote(), 412.50m);

        await Assert.ThrowsAsync<PaymentException>(() => service.ReleaseAsync(lost with { ProviderId = "pix-1" }));
        await Assert.ThrowsAsync<PaymentException>(() => service.ReleaseAsync(lost with { State = PaymentState.Paid }));
        Assert.True((await service.ReleaseAsync(lost)).AllowsAnother);

        _payer.Pay = _ => new PaymentUpdate("pix-2", PaymentState.Paid, null, null);
        await service.PayAsync(Card, Due, Quote(), 412.50m);
    }

    [Fact]
    public async Task Found_as_sending_after_a_restart_it_is_unknown()
    {
        var left = new BillPayment(Card, Due, "ref", false, PaymentMethod.Pix, 10m, PaymentState.Sending, null, _time.GetUtcNow(), _time.GetUtcNow());
        await _store.TryStartAsync(left, Ct);

        Assert.Equal(PaymentState.Unknown, Assert.Single(await Service().ReadAsync(Ct)).State);
    }

    [Fact]
    public async Task Without_the_database_nothing_is_sent()
    {
        _store.Down = new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => Service().PayAsync(Card, Due, Quote(), 412.50m));

        Assert.Empty(_payer.Orders);
    }

    [Fact]
    public async Task A_database_that_fails_after_the_payment_gets_the_answer_later()
    {
        _payer.Pay = _ =>
        {
            _store.Down = new TimeoutException();
            return new PaymentUpdate("pix-1", PaymentState.Paid, null, null);
        };
        BillPaymentService service = Service();

        Assert.Equal(PaymentState.Paid, (await service.PayAsync(Card, Due, Quote(), 412.50m)).State);
        Assert.Equal(PaymentState.Sending, _store.Stored.Values.Single().State);

        _store.Down = null;
        Assert.Equal(PaymentState.Paid, Assert.Single(await service.ReadAsync(Ct)).State);
        Assert.Equal(PaymentState.Paid, _store.Stored.Values.Single().State);
    }

    [Fact]
    public async Task Only_the_amount_of_the_code_is_paid()
    {
        BillPaymentService service = Service();
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.51m));
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote() with { Amount = null }, 0m));
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote() with { Problem = "Vencido." }, 412.50m));
        Assert.Empty(_payer.Orders);

        await service.PayAsync(Card, Due, Quote() with { Amount = null }, 640m);
        Assert.Equal((640m, true), (_payer.Orders[0].Amount, _payer.Orders[0].IsOpenAmount));
    }

    [Fact]
    public async Task The_test_environment_does_not_pay_a_real_bill()
    {
        _payer.Account = PayerAccount.Test;
        BillPaymentService service = Service();
        BillPayment test = await service.PayAsync(Card, Due, Quote(), 412.50m);
        Assert.True(test.IsTest);

        _payer.Account = PayerAccount.Real;
        Assert.Empty(await service.ReadAsync(Ct));
        await Assert.ThrowsAsync<PaymentException>(() => service.CheckAsync(test, Ct));
        Assert.False((await service.PayAsync(Card, Due, Quote(), 412.50m)).IsTest);
    }

    [Fact]
    public async Task Without_a_key_or_in_demonstration_mode_nothing_is_paid()
    {
        _payer.Account = PayerAccount.None;
        await Assert.ThrowsAsync<PaymentException>(() => Service().PayAsync(Card, Due, Quote(), 412.50m));

        _payer.Account = PayerAccount.Real;
        await _settings.SaveAsync(new MystatsSettings { DemoMode = true }, Ct);
        BillPaymentService service = Service();
        Assert.Equal(PayerAccount.None, service.Account);
        await Assert.ThrowsAsync<PaymentException>(() => service.PayAsync(Card, Due, Quote(), 412.50m));
        await Assert.ThrowsAsync<PaymentException>(() => service.BalanceAsync(Ct));
        Assert.Empty(_payer.Orders);
    }

    [Fact]
    public void The_key_lives_in_the_vault_and_says_when_it_changes()
    {
        var vault = new InMemorySecretVault();
        var keys = new PaymentKeyStore(vault);
        int changes = 0;
        keys.Changed += (_, _) => changes++;

        keys.Set("$aact_hmlg_exemplo");
        Assert.Equal("$aact_hmlg_exemplo", keys.Get()!.Reveal());
        Assert.Equal("$aact_hmlg_exemplo", vault.Read(PaymentKeyStore.VaultName));
        keys.Delete();

        Assert.Null(keys.Get());
        Assert.Equal(2, changes);
    }
}
