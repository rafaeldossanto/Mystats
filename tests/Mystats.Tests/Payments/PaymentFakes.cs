using Mystats.Core.Payments;

namespace Mystats.Tests.Payments;

/// <summary>Made-up codes with valid check digits. They pay nobody.</summary>
internal static class SampleCodes
{
    /// <summary>The example of the documentation of Asaas: R$ 29,90.</summary>
    public const string Boleto = "03399.77779 29900.000000 04751.101017 1 81510000002990";

    /// <summary>The example of the manual of the Central Bank.</summary>
    public const string Pix = "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***63041D3D";
}

/// <summary>A paying account that answers what a test says, and counts what it was asked to pay.</summary>
internal sealed class FakePayer : IBillPayer
{
    private PayerAccount _account = PayerAccount.Real;

    public event EventHandler? AccountChanged;

    public PayerAccount Account
    {
        get => _account;
        set
        {
            _account = value;
            AccountChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public decimal Balance { get; set; } = 5000m;

    public Func<PaymentCode, PaymentQuote> Quote { get; set; } =
        code => new PaymentQuote(code, "BANCO EXEMPLO S.A.", "00.000.000/0001-00", "Banco Exemplo", 412.50m, null, null, null, null);

    public Func<PaymentOrder, PaymentUpdate> Pay { get; set; } = _ => new PaymentUpdate("pix-1", PaymentState.Processing, null, null);

    public Func<string, PaymentUpdate> State { get; set; } = id => new PaymentUpdate(id, PaymentState.Paid, null, null);

    public Func<string, PaymentUpdate?> Find { get; set; } = _ => null;

    public List<PaymentOrder> Orders { get; } = [];

    public Task<decimal> BalanceAsync(CancellationToken cancellationToken = default) => Task.FromResult(Balance);

    public Task<PaymentQuote> QuoteAsync(PaymentCode code, CancellationToken cancellationToken = default) => Answer(() => Quote(code));

    public Task<PaymentUpdate> PayAsync(PaymentOrder order, CancellationToken cancellationToken = default)
    {
        Orders.Add(order);
        return Answer(() => Pay(order));
    }

    public Task<PaymentUpdate> StateAsync(PaymentMethod method, string providerId, CancellationToken cancellationToken = default) => Answer(() => State(providerId));

    public Task<PaymentUpdate?> FindAsync(PaymentMethod method, string reference, CancellationToken cancellationToken = default) => Answer(() => Find(reference));

    private static Task<T> Answer<T>(Func<T> answer)
    {
        try
        {
            return Task.FromResult(answer());
        }
        catch (Exception ex)
        {
            return Task.FromException<T>(ex);
        }
    }
}

/// <summary>The payments in memory, with the rule of the database: a bill has one payment at a time.</summary>
internal sealed class FakePaymentStore : IBillPaymentStore
{
    public Dictionary<string, BillPayment> Stored { get; } = new(StringComparer.Ordinal);

    /// <summary>What the database throws, or <c>null</c> while it answers.</summary>
    public Exception? Down { get; set; }

    public Task<IReadOnlyList<BillPayment>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Down is { } down ? Task.FromException<IReadOnlyList<BillPayment>>(down) : Task.FromResult<IReadOnlyList<BillPayment>>(Stored.Values.ToList());

    public Task<bool> TryStartAsync(BillPayment payment, CancellationToken cancellationToken = default)
    {
        if (Down is { } down)
        {
            return Task.FromException<bool>(down);
        }

        if (Stored.TryGetValue(Key(payment), out BillPayment? other) && !other.AllowsAnother)
        {
            return Task.FromResult(false);
        }

        Stored[Key(payment)] = payment;
        return Task.FromResult(true);
    }

    public Task SaveAsync(BillPayment payment, CancellationToken cancellationToken = default)
    {
        if (Down is { } down)
        {
            return Task.FromException(down);
        }

        if (Stored.GetValueOrDefault(Key(payment))?.Reference == payment.Reference)
        {
            Stored[Key(payment)] = payment;
        }

        return Task.CompletedTask;
    }

    private static string Key(BillPayment payment) => $"{payment.IsTest}|{payment.AccountId}|{payment.DueDate}";
}
