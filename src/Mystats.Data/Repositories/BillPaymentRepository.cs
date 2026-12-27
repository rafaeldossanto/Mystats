using Mystats.Core.Payments;
using Mystats.Data.Documents;
using MongoDB.Driver;

namespace Mystats.Data.Repositories;

/// <summary>The payments made by the app (<c>finance_payments</c>).</summary>
public sealed class BillPaymentRepository(MystatsDatabase database)
    : RepositoryBase<FinancePaymentDocument>(database, CollectionNames.FinancePayments), IBillPaymentStore
{
    private static readonly PaymentState[] AllowAnother = [PaymentState.Failed, PaymentState.Cancelled, PaymentState.Refunded];

    /// <inheritdoc />
    public async Task<IReadOnlyList<BillPayment>> GetAllAsync(CancellationToken cancellationToken = default) =>
        (await Collection.Find(FilterDefinition<FinancePaymentDocument>.Empty).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(ToPayment).ToList();

    /// <inheritdoc />
    /// <remarks>
    /// The unique index decides: the write either takes the place of a payment that allows another one or inserts the bill's
    /// first, and an insert over any other payment is a duplicate key.
    /// </remarks>
    public async Task<bool> TryStartAsync(BillPayment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        FinancePaymentDocument document = ToDocument(payment);
        FilterDefinition<FinancePaymentDocument> free = Builders<FinancePaymentDocument>.Filter.And(
            Builders<FinancePaymentDocument>.Filter.Eq(d => d.BillKey, document.BillKey),
            Builders<FinancePaymentDocument>.Filter.In(d => d.State, AllowAnother));
        try
        {
            await Collection.ReplaceOneAsync(free, document, new ReplaceOptions { IsUpsert = true }, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(BillPayment payment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payment);
        FinancePaymentDocument document = ToDocument(payment);
        await Collection.ReplaceOneAsync(d => d.BillKey == document.BillKey && d.Reference == document.Reference, document,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static string Key(BillPayment payment) => $"{(payment.IsTest ? "test" : "real")}|{payment.AccountId}|{payment.DueDate}";

    private static FinancePaymentDocument ToDocument(BillPayment payment) => new()
    {
        BillKey = Key(payment),
        AccountId = payment.AccountId,
        DueDate = payment.DueDate,
        Reference = payment.Reference,
        IsTest = payment.IsTest,
        Method = payment.Method,
        Amount = payment.Amount,
        State = payment.State,
        ProviderId = payment.ProviderId,
        StartedAt = payment.StartedAt,
        UpdatedAt = payment.UpdatedAt,
    };

    private static BillPayment ToPayment(FinancePaymentDocument document) => new(
        document.AccountId, document.DueDate, document.Reference, document.IsTest, document.Method, document.Amount,
        document.State, document.ProviderId, document.StartedAt, document.UpdatedAt);
}
