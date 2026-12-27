using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Payments;

namespace Mystats.Sources.Finance.Asaas;

/// <summary>Pays with the balance of the owner's Asaas account, with the key in the vault of this PC.</summary>
internal sealed class AsaasPayer(AsaasClient client, IPaymentKeyStore keys, TimeProvider time) : IBillPayer
{
    private const string Description = "Fatura do cartão ";

    /// <inheritdoc />
    public PayerAccount Account => AsaasClient.AccountOf(keys.Get());

    /// <inheritdoc />
    public event EventHandler? AccountChanged
    {
        add => keys.Changed += value;
        remove => keys.Changed -= value;
    }

    /// <inheritdoc />
    public Task<decimal> BalanceAsync(CancellationToken cancellationToken = default) => client.GetBalanceAsync(Key(), cancellationToken);

    /// <inheritdoc />
    public async Task<PaymentQuote> QuoteAsync(PaymentCode code, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(code);
        string today = DayKey.Today(time);
        if (code.Method == PaymentMethod.Pix)
        {
            AsaasClient.PixQuoteDto pix = await client.DecodePixAsync(Key(), code.Text, today, cancellationToken).ConfigureAwait(false);
            string? problem = pix.CanBePaid == false
                ? AsaasClient.Clean(pix.CannotBePaidReason) is { Length: > 0 } reason ? "Este código não pode ser pago: " + reason : "Este código não pode ser pago."
                : pix.Finality is { Length: > 0 } ? "Este Pix é de saque ou troco, não de uma fatura."
                : null;
            return new PaymentQuote(code, Text(pix.Receiver?.Name) ?? Text(pix.Receiver?.TradingName), Text(pix.Receiver?.CpfCnpj),
                Text(pix.Receiver?.IspbName), Asked(pix.TotalValue ?? pix.Value), null, null, null, problem);
        }

        AsaasClient.BillQuoteDto bill = await client.SimulateBillAsync(Key(), code.Text, cancellationToken).ConfigureAwait(false);
        AsaasClient.SlipDto? slip = bill.BankSlipInfo;
        return new PaymentQuote(code, Text(slip?.BeneficiaryName) ?? Text(slip?.CompanyName), Text(slip?.BeneficiaryCpfCnpj), null, Asked(slip?.Value),
            bill.Fee, string.CompareOrdinal(bill.MinimumScheduleDate, today) > 0 ? bill.MinimumScheduleDate : null, Asked(slip?.TotalPaidValue), null);
    }

    /// <inheritdoc />
    public async Task<PaymentUpdate> PayAsync(PaymentOrder order, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(order);
        string description = Description + order.Reference;
        PaymentUpdate? update = order.Code.Method == PaymentMethod.Pix
            ? Update(await client.PayPixAsync(Key(), order.Code.Text, order.Amount, description, cancellationToken).ConfigureAwait(false))
            : Update(await client.PayBillAsync(Key(), order.Code.Text, order.IsOpenAmount ? order.Amount : null, description, order.Reference, cancellationToken)
                .ConfigureAwait(false));
        return update ?? throw new PaymentException("O Asaas não respondeu se pagou.", PaymentProblem.Uncertain);
    }

    /// <inheritdoc />
    public async Task<PaymentUpdate> StateAsync(PaymentMethod method, string providerId, CancellationToken cancellationToken = default) =>
        (method == PaymentMethod.Pix
            ? Update(await client.GetPixAsync(Key(), providerId, cancellationToken).ConfigureAwait(false))
            : Update(await client.GetBillAsync(Key(), providerId, cancellationToken).ConfigureAwait(false)))
        ?? throw new PaymentException("O Asaas devolveu uma resposta inesperada.", PaymentProblem.Unavailable);

    /// <inheritdoc />
    public async Task<PaymentUpdate?> FindAsync(PaymentMethod method, string reference, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(reference);
        return method == PaymentMethod.Pix
            ? (await client.ListPixAsync(Key(), cancellationToken).ConfigureAwait(false))
                .Where(p => p.Description?.Contains(reference, StringComparison.Ordinal) == true).Select(Update).FirstOrDefault()
            : (await client.ListBillsAsync(Key(), cancellationToken).ConfigureAwait(false))
                .Where(b => b.ExternalReference == reference).Select(Update).FirstOrDefault();
    }

    // A state Asaas adds later is not a result: the payment stays in progress.
    private static PaymentUpdate? Update(AsaasClient.PixDto pix) => string.IsNullOrEmpty(pix.Id) ? null : new PaymentUpdate(pix.Id, pix.Status switch
    {
        "DONE" => PaymentState.Paid,
        "REFUSED" => PaymentState.Failed,
        "CANCELLED" => PaymentState.Cancelled,
        "AWAITING_CRITICAL_ACTION_AUTHORIZATION" or "AWAITING_FACEMATCH_AUTHORIZATION" => PaymentState.NeedsApproval,
        _ => PaymentState.Processing,
    }, pix.Value, Text(pix.RefusalReason));

    private static PaymentUpdate? Update(AsaasClient.BillDto bill) => string.IsNullOrEmpty(bill.Id) ? null : new PaymentUpdate(bill.Id, bill.Status switch
    {
        "PAID" => PaymentState.Paid,
        "FAILED" => PaymentState.Failed,
        "CANCELLED" => PaymentState.Cancelled,
        "REFUNDED" => PaymentState.Refunded,
        _ => PaymentState.Processing,
    }, bill.Value, Text(bill.FailReasons?.FirstOrDefault()));

    private static decimal? Asked(decimal? value) => value is > 0 ? value : null;

    private static string? Text(string? value) => AsaasClient.Clean(value) is { Length: > 0 } text ? text : null;

    private SecretValue Key() => keys.Get() ?? throw new PaymentException("Falta a chave do Asaas em Configurações, Finanças.");
}

/// <summary>
/// The check of a new Asaas key: how it starts, and then a question about the balance. Only a refusal counts as a problem, so a
/// key can be stored without internet.
/// </summary>
internal sealed class AsaasKeyCheck(AsaasClient client) : IPaymentKeyCheck
{
    /// <inheritdoc />
    public async Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);

        // A header takes only these characters, so anything else is a paste gone wrong.
        if (key.Length == 0 || !key.All(c => c is > ' ' and <= '~') || AsaasClient.AccountOf(new SecretValue(key)) == PayerAccount.None)
        {
            return "Uma chave do Asaas começa com $aact_prod_ (ou $aact_hmlg_, a de teste). Confira se copiou a chave inteira.";
        }

        try
        {
            await client.GetBalanceAsync(new SecretValue(key), cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (PaymentException ex)
        {
            return ex.Problem == PaymentProblem.KeyRefused ? ex.Message : null;
        }
    }
}
