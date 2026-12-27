namespace Mystats.Core.Payments;

/// <summary>Where a payment stands.</summary>
public enum PaymentState
{
    /// <summary>Written down and being sent. Found like this after a restart, it counts as <see cref="Unknown"/>.</summary>
    Sending,

    /// <summary>Taken by the provider, which has not finished it.</summary>
    Processing,

    /// <summary>Waiting for the owner to authorize it at the provider.</summary>
    NeedsApproval,

    /// <summary>Sent without an answer: it may have been paid. Only a look at the provider tells.</summary>
    Unknown,

    /// <summary>Paid.</summary>
    Paid,

    /// <summary>Refused: no money left.</summary>
    Failed,

    /// <summary>Cancelled before it was paid, or known not to have been made.</summary>
    Cancelled,

    /// <summary>Paid and given back.</summary>
    Refunded,
}

/// <summary>Which account pays.</summary>
public enum PayerAccount
{
    /// <summary>None: there is no key, or the app is in demonstration mode.</summary>
    None,

    /// <summary>The provider's test environment: no real money.</summary>
    Test,

    /// <summary>The owner's account, with real money.</summary>
    Real,
}

/// <summary>A payment of a card bill. It never carries the code or who receives it.</summary>
/// <param name="AccountId">The card's account id.</param>
/// <param name="DueDate">When the bill is due, <c>yyyy-MM-dd</c>: with the card, it says which bill it is.</param>
/// <param name="Reference">A random text sent along, to find the payment at the provider.</param>
/// <param name="IsTest">Whether it was made in the provider's test environment.</param>
/// <param name="Method">Pix or boleto.</param>
/// <param name="Amount">The amount.</param>
/// <param name="State">Where it stands.</param>
/// <param name="ProviderId">The provider's id, once it answered.</param>
/// <param name="StartedAt">When it was sent (UTC).</param>
/// <param name="UpdatedAt">When its state was last seen (UTC).</param>
public sealed record BillPayment(
    string AccountId,
    string DueDate,
    string Reference,
    bool IsTest,
    PaymentMethod Method,
    decimal Amount,
    PaymentState State,
    string? ProviderId,
    DateTimeOffset StartedAt,
    DateTimeOffset UpdatedAt)
{
    /// <summary>Whether it is neither paid nor known to have failed.</summary>
    public bool IsPending => State is PaymentState.Sending or PaymentState.Processing or PaymentState.NeedsApproval or PaymentState.Unknown;

    /// <summary>Whether the bill can be paid again: only when it is certain that this payment took no money.</summary>
    public bool AllowsAnother => State is PaymentState.Failed or PaymentState.Cancelled or PaymentState.Refunded;
}

/// <summary>What the provider says about a code before it is paid.</summary>
/// <param name="Code">The code.</param>
/// <param name="Receiver">Who receives, or <c>null</c> when the provider does not say.</param>
/// <param name="ReceiverDocument">The receiver's CPF or CNPJ, as the provider shows it.</param>
/// <param name="ReceiverBank">The receiver's bank.</param>
/// <param name="Amount">What the code asks for today, or <c>null</c> when it leaves the amount open.</param>
/// <param name="Fee">What the provider charges, when it says so beforehand.</param>
/// <param name="StartsOn">The day it will be paid when that is not today, <c>yyyy-MM-dd</c>.</param>
/// <param name="AlreadyPaid">What was already paid with this code, when any.</param>
/// <param name="Problem">Why it cannot be paid, or <c>null</c>.</param>
public sealed record PaymentQuote(
    PaymentCode Code,
    string? Receiver,
    string? ReceiverDocument,
    string? ReceiverBank,
    decimal? Amount,
    decimal? Fee,
    string? StartsOn,
    decimal? AlreadyPaid,
    string? Problem);

/// <summary>What to pay.</summary>
/// <param name="Code">The code.</param>
/// <param name="Amount">The amount the owner confirmed.</param>
/// <param name="IsOpenAmount">Whether the code leaves the amount open.</param>
/// <param name="Reference">The text to send along.</param>
public sealed record PaymentOrder(PaymentCode Code, decimal Amount, bool IsOpenAmount, string Reference);

/// <summary>What the provider says about a payment.</summary>
/// <param name="ProviderId">The provider's id.</param>
/// <param name="State">Where it stands.</param>
/// <param name="Amount">The amount, when the provider says it.</param>
/// <param name="Reason">Why it failed, in the provider's words, for the screen only.</param>
public sealed record PaymentUpdate(string ProviderId, PaymentState State, decimal? Amount, string? Reason);

/// <summary>Why a payment, or a question about one, did not go through.</summary>
public enum PaymentProblem
{
    /// <summary>Refused: no money left.</summary>
    Refused,

    /// <summary>The key was refused, or it lacks a permission: no money left.</summary>
    KeyRefused,

    /// <summary>The provider was not reached or could not answer a question: no money left.</summary>
    Unavailable,

    /// <summary>The order was sent and no clear answer came: the money may have left.</summary>
    Uncertain,
}

/// <summary>
/// A payment, or a question about one, that did not go through. The message is in Portuguese and for the screen only: it can
/// quote the provider, so it is never logged.
/// </summary>
/// <param name="message">What to tell the owner.</param>
/// <param name="problem">Why.</param>
public sealed class PaymentException(string message, PaymentProblem problem = PaymentProblem.Refused) : Exception(message)
{
    /// <summary>Why.</summary>
    public PaymentProblem Problem { get; } = problem;

    /// <summary>Whether the money may have left all the same, so nothing is tried again before looking at the provider.</summary>
    public bool IsUncertain => Problem == PaymentProblem.Uncertain;
}

/// <summary>The account that pays the bills, at a provider.</summary>
public interface IBillPayer
{
    /// <summary>Which account pays now.</summary>
    PayerAccount Account { get; }

    /// <summary>Raised when the account changes: a key was stored or removed.</summary>
    event EventHandler? AccountChanged;

    /// <summary>The money available.</summary>
    /// <exception cref="PaymentException">The provider did not say.</exception>
    Task<decimal> BalanceAsync(CancellationToken cancellationToken = default);

    /// <summary>Who receives and how much a code asks for. Moves nothing.</summary>
    /// <exception cref="PaymentException">The provider refused the code or did not answer.</exception>
    Task<PaymentQuote> QuoteAsync(PaymentCode code, CancellationToken cancellationToken = default);

    /// <summary>Pays. It is sent once and never again by itself.</summary>
    /// <exception cref="PaymentException">It was refused, or nobody knows (<see cref="PaymentException.IsUncertain"/>).</exception>
    Task<PaymentUpdate> PayAsync(PaymentOrder order, CancellationToken cancellationToken = default);

    /// <summary>Where a payment stands.</summary>
    /// <exception cref="PaymentException">The provider did not say.</exception>
    Task<PaymentUpdate> StateAsync(PaymentMethod method, string providerId, CancellationToken cancellationToken = default);

    /// <summary>Looks for a payment by the reference sent along, or <c>null</c> when it is not among the latest ones.</summary>
    /// <exception cref="PaymentException">The provider did not say.</exception>
    Task<PaymentUpdate?> FindAsync(PaymentMethod method, string reference, CancellationToken cancellationToken = default);
}

/// <summary>Tells whether a key of the paying account can be used, before it is stored.</summary>
public interface IPaymentKeyCheck
{
    /// <summary>What is wrong with the key, in Portuguese, or <c>null</c> when it can be stored.</summary>
    Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>The payments made by the app: one per bill, so that a bill is never paid twice.</summary>
public interface IBillPaymentStore
{
    /// <summary>The payment of each bill.</summary>
    Task<IReadOnlyList<BillPayment>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes a payment down before it is sent. Returns <c>false</c>, and writes nothing, when the bill has a payment that does
    /// not allow another one. The check and the write are one step in the database.
    /// </summary>
    Task<bool> TryStartAsync(BillPayment payment, CancellationToken cancellationToken = default);

    /// <summary>Writes the new state of a payment that was started. Does nothing when the bill has another payment by now.</summary>
    Task SaveAsync(BillPayment payment, CancellationToken cancellationToken = default);
}
