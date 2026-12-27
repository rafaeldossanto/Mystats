using System.Collections.Concurrent;
using Mystats.Core.Config;

namespace Mystats.Core.Payments;

/// <summary>
/// Pays card bills with real money, from the account of <see cref="IBillPayer"/>. Three rules keep a bill from being paid twice:
/// the payment is written down before it is sent, a bill with a payment that may have taken money accepts no other, and an
/// answer that did not come is never read as "not paid". Nothing here retries a payment.
/// </summary>
public sealed class BillPaymentService(IBillPayer payer, IBillPaymentStore store, ISettingsStore settings, TimeProvider time)
{
    private const int ReferenceLength = 12;

    // By reference: what is being sent now, and what could not be written down after it was sent.
    private readonly ConcurrentDictionary<string, bool> _sending = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, BillPayment> _unsaved = new(StringComparer.Ordinal);

    /// <summary>Which account pays now. None in demonstration mode, whatever the key.</summary>
    public PayerAccount Account => settings.Current.DemoMode ? PayerAccount.None : payer.Account;

    /// <summary>Raised when a key was stored or removed.</summary>
    public event EventHandler? AccountChanged
    {
        add => payer.AccountChanged += value;
        remove => payer.AccountChanged -= value;
    }

    /// <summary>The money available to pay.</summary>
    /// <exception cref="PaymentException">The provider did not say.</exception>
    public Task<decimal> BalanceAsync(CancellationToken cancellationToken = default)
    {
        EnsureAccount();
        return payer.BalanceAsync(cancellationToken);
    }

    /// <summary>Who receives and how much a code asks for. Moves nothing.</summary>
    /// <exception cref="PaymentException">The provider refused the code or did not answer.</exception>
    public Task<PaymentQuote> QuoteAsync(PaymentCode code, CancellationToken cancellationToken = default)
    {
        EnsureAccount();
        return payer.QuoteAsync(code, cancellationToken);
    }

    /// <summary>The payment of each bill, made with the kind of account in use now.</summary>
    public async Task<IReadOnlyList<BillPayment>> ReadAsync(CancellationToken cancellationToken = default)
    {
        foreach (BillPayment late in _unsaved.Values)
        {
            await store.SaveAsync(late, cancellationToken).ConfigureAwait(false);
            _unsaved.TryRemove(new KeyValuePair<string, BillPayment>(late.Reference, late));
        }

        bool isTest = Account == PayerAccount.Test;
        return (await store.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(p => p.IsTest == isTest)
            .Select(p => p.State == PaymentState.Sending && !_sending.ContainsKey(p.Reference) ? p with { State = PaymentState.Unknown } : p)
            .ToList();
    }

    /// <summary>
    /// Pays a bill with a code the owner looked at and confirmed. An answer that did not come gives a payment in
    /// <see cref="PaymentState.Unknown"/>, not an exception.
    /// </summary>
    /// <param name="accountId">The card's account id.</param>
    /// <param name="dueDate">When the bill is due.</param>
    /// <param name="quote">What the provider said about the code.</param>
    /// <param name="amount">The amount the owner confirmed.</param>
    /// <exception cref="PaymentException">It was refused and no money left.</exception>
    public async Task<BillPayment> PayAsync(string accountId, string dueDate, PaymentQuote quote, decimal amount)
    {
        ArgumentException.ThrowIfNullOrEmpty(accountId);
        ArgumentException.ThrowIfNullOrEmpty(dueDate);
        ArgumentNullException.ThrowIfNull(quote);
        EnsureAccount();
        if (quote.Problem is { } problem)
        {
            throw new PaymentException(problem);
        }

        if (amount <= 0 || (quote.Amount is { } asked && asked != amount))
        {
            throw new PaymentException("O valor não é o que o código pede. Confira o código de novo.");
        }

        DateTimeOffset now = time.GetUtcNow();
        var payment = new BillPayment(accountId, dueDate, Guid.NewGuid().ToString("N")[..ReferenceLength], Account == PayerAccount.Test,
            quote.Code.Method, amount, PaymentState.Sending, null, now, now);
        _sending[payment.Reference] = true;
        try
        {
            // Without this note there is no payment: a database that does not answer stops it here.
            if (!await store.TryStartAsync(payment).ConfigureAwait(false))
            {
                throw new PaymentException("Esta fatura já tem um pagamento. Confira o pagamento antes de fazer outro.");
            }

            PaymentUpdate update;
            try
            {
                update = await payer.PayAsync(new PaymentOrder(quote.Code, amount, quote.Amount is null, payment.Reference)).ConfigureAwait(false);
            }
            catch (PaymentException ex) when (!ex.IsUncertain)
            {
                await NoteAsync(payment with { State = PaymentState.Failed, UpdatedAt = time.GetUtcNow() }).ConfigureAwait(false);
                throw;
            }
            catch (Exception)
            {
                // Whatever it was, the order may have arrived.
                return await NoteAsync(payment with { State = PaymentState.Unknown, UpdatedAt = time.GetUtcNow() }).ConfigureAwait(false);
            }

            BillPayment answered = await NoteAsync(Apply(payment, update)).ConfigureAwait(false);
            return answered.AllowsAnother ? throw Refused(update) : answered;
        }
        finally
        {
            _sending.TryRemove(payment.Reference, out _);
        }
    }

    /// <summary>Asks the provider where a payment stands. One it does not find stays <see cref="PaymentState.Unknown"/>.</summary>
    /// <exception cref="PaymentException">The provider did not say.</exception>
    public async Task<BillPayment> CheckAsync(BillPayment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        EnsureAccount();
        if (payment.IsTest != (Account == PayerAccount.Test))
        {
            throw new PaymentException("Este pagamento foi feito com outra chave do Asaas.");
        }

        PaymentUpdate? update = payment.ProviderId is { } id
            ? await payer.StateAsync(payment.Method, id, cancellationToken).ConfigureAwait(false)
            : await payer.FindAsync(payment.Method, payment.Reference, cancellationToken).ConfigureAwait(false);
        BillPayment seen = update is null
            ? payment with { State = PaymentState.Unknown, UpdatedAt = time.GetUtcNow() }
            : Apply(payment, update);
        return await NoteAsync(seen).ConfigureAwait(false);
    }

    /// <summary>
    /// Lets the bill be paid again, on the owner's word that a payment without an answer was not made. Refused for a payment
    /// the provider knows.
    /// </summary>
    public Task<BillPayment> ReleaseAsync(BillPayment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return payment is { State: PaymentState.Unknown, ProviderId: null }
            ? NoteAsync(payment with { State = PaymentState.Cancelled, UpdatedAt = time.GetUtcNow() })
            : throw new PaymentException("Este pagamento existe no Asaas e não pode ser liberado.");
    }

    private BillPayment Apply(BillPayment payment, PaymentUpdate update) => payment with
    {
        ProviderId = update.ProviderId,
        State = update.State,
        Amount = update.Amount ?? payment.Amount,
        UpdatedAt = time.GetUtcNow(),
    };

    private static PaymentException Refused(PaymentUpdate update) =>
        new(string.IsNullOrWhiteSpace(update.Reason) ? "O Asaas recusou o pagamento." : "O Asaas recusou o pagamento: " + update.Reason);

    // The money already moved or not: a database that fails now changes nothing about it, and the note is written later. If the
    // app closes first, the payment is found as "sending" and looked up at the provider.
    private async Task<BillPayment> NoteAsync(BillPayment payment)
    {
        try
        {
            await store.SaveAsync(payment).ConfigureAwait(false);
            _unsaved.TryRemove(payment.Reference, out _);
        }
        catch (Exception)
        {
            _unsaved[payment.Reference] = payment;
        }

        return payment;
    }

    private void EnsureAccount()
    {
        if (Account == PayerAccount.None)
        {
            throw new PaymentException("Falta a chave do Asaas em Configurações, Finanças.");
        }
    }
}
