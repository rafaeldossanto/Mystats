using Mystats.Core.Payments;

namespace Mystats.Data.Documents;

/// <summary>The kind of a finance account.</summary>
public enum FinanceAccountKind
{
    /// <summary>Checking account.</summary>
    Checking,

    /// <summary>Savings account.</summary>
    Savings,

    /// <summary>Credit card. Its <see cref="FinanceAccountDocument.Balance"/> is the amount owed.</summary>
    CreditCard,

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>An account (<c>finance_accounts</c>). Unique key: <see cref="ProviderId"/>.</summary>
public sealed record FinanceAccountDocument
{
    /// <summary>The provider's account id.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>The Pluggy Item the account belongs to.</summary>
    public string ItemId { get; init; } = "";

    /// <summary>Institution name.</summary>
    public string Institution { get; init; } = "";

    /// <summary>Account name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Account kind.</summary>
    public FinanceAccountKind Kind { get; init; }

    /// <summary>ISO currency code, for example <c>BRL</c>.</summary>
    public string Currency { get; init; } = "BRL";

    /// <summary>Balance. For a credit card, the amount currently owed.</summary>
    public decimal Balance { get; init; }

    /// <summary>Credit card limit.</summary>
    public decimal? CreditLimit { get; init; }

    /// <summary>Credit card limit still available.</summary>
    public decimal? AvailableCredit { get; init; }

    /// <summary>Bank update time from a complete card read with an explicit balance. Missing on older imports.</summary>
    public DateTimeOffset? CardSourceAt { get; init; }

    /// <summary>When the provider data was read (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>Only the fields needed for bill attribution. Never store a card number or copy the description.</summary>
public sealed record CardTransactionInfo(
    string? BillId, string? PurchaseDate, int? InstallmentNumber, int? TotalInstallments, bool PaymentHint);

/// <summary>A payment reported by the issuer, for matching against the credit on the card.</summary>
public sealed record CardPayment(string Date, decimal Amount);

/// <summary>Direction of a transaction. The amount is always positive.</summary>
public enum FinanceTransactionDirection
{
    /// <summary>Money in.</summary>
    In,

    /// <summary>Money out (spending).</summary>
    Out,
}

/// <summary>Whether a transaction settled.</summary>
public enum FinanceTransactionStatus
{
    /// <summary>Settled.</summary>
    Posted,

    /// <summary>Not settled yet.</summary>
    Pending,
}

/// <summary>
/// A transaction as stored (<c>finance_transactions</c>). Unique key: <see cref="ProviderId"/>. The description and
/// merchant are encrypted; repositories take and return <see cref="Repositories.FinanceTransactionData"/> with plain text.
/// </summary>
public sealed record FinanceTransactionDocument
{
    /// <summary>The provider's transaction id.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>The provider's account id.</summary>
    public string AccountId { get; init; } = "";

    /// <summary>Transaction day, <c>yyyy-MM-dd</c>.</summary>
    public string Date { get; init; } = "";

    /// <summary>Always positive; the sign is in <see cref="Direction"/>.</summary>
    public decimal Amount { get; init; }

    /// <summary>In or out.</summary>
    public FinanceTransactionDirection Direction { get; init; }

    /// <summary>Description, encrypted (<c>v1:...</c>).</summary>
    public string DescriptionCipher { get; init; } = "";

    /// <summary>Merchant name, encrypted (<c>v1:...</c>).</summary>
    public string? MerchantCipher { get; init; }

    /// <summary>Category.</summary>
    public string? Category { get; init; }

    /// <summary>Card cycle and installment metadata, absent on older imports.</summary>
    public CardTransactionInfo? Card { get; init; }

    /// <summary>Settled or pending.</summary>
    public FinanceTransactionStatus Status { get; init; }
}

/// <summary>
/// What the owner said about a payee (<c>finance_payee_rules</c>). Unique key: <see cref="RuleId"/>, which is random; the payee
/// is encrypted, and repositories take and return <see cref="Mystats.Core.Overview.PayeeRule"/>.
/// </summary>
public sealed record FinancePayeeRuleDocument
{
    /// <summary>A random id.</summary>
    public string RuleId { get; init; } = "";

    /// <summary>The payee, encrypted (<c>v1:...</c>).</summary>
    public string PayeeCipher { get; init; } = "";

    /// <summary>The category to use, by the provider's name, or <c>null</c> to keep the provider's.</summary>
    public string? Category { get; init; }

    /// <summary>Whether the payee charges once a year.</summary>
    public bool Annual { get; init; }

    /// <summary>Whether the payee is a subscription, or <c>null</c> when the owner did not say.</summary>
    public bool? Subscription { get; init; }

    /// <summary>What the owner calls the subscription, encrypted (<c>v1:...</c>), or <c>null</c>.</summary>
    public string? NameCipher { get; init; }

    /// <summary>When the rule was written (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>
/// A card bill the app paid (<c>finance_payments</c>). Unique key: <see cref="BillKey"/>, so a bill has one payment at a time.
/// Neither the payment code nor who receives is stored.
/// </summary>
public sealed record FinancePaymentDocument
{
    /// <summary>Which bill it is: the kind of account that pays, the card and the due date.</summary>
    public string BillKey { get; init; } = "";

    /// <summary>The card's account id.</summary>
    public string AccountId { get; init; } = "";

    /// <summary>When the bill is due, <c>yyyy-MM-dd</c>.</summary>
    public string DueDate { get; init; } = "";

    /// <summary>The random text sent along with the payment.</summary>
    public string Reference { get; init; } = "";

    /// <summary>Whether it was made in the provider's test environment.</summary>
    public bool IsTest { get; init; }

    /// <summary>Pix or boleto.</summary>
    public PaymentMethod Method { get; init; }

    /// <summary>The amount.</summary>
    public decimal Amount { get; init; }

    /// <summary>Where it stands.</summary>
    public PaymentState State { get; init; }

    /// <summary>The provider's id, once it answered.</summary>
    public string? ProviderId { get; init; }

    /// <summary>When it was sent (UTC).</summary>
    public DateTimeOffset StartedAt { get; init; }

    /// <summary>When its state was last seen (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>Whether a card bill still needs payment.</summary>
public enum FinanceBillStatus
{
    /// <summary>The cycle is still open.</summary>
    Open,

    /// <summary>Closed and waiting for payment.</summary>
    Closed,

    /// <summary>Paid.</summary>
    Paid,

    /// <summary>Past the due date and unpaid.</summary>
    Overdue,
}

/// <summary>A credit card bill (<c>finance_bills</c>). Unique key: <see cref="ProviderId"/>.</summary>
public sealed record FinanceBillDocument
{
    /// <summary>The provider's bill id.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>The provider's account id (the card).</summary>
    public string AccountId { get; init; } = "";

    /// <summary>Due date, <c>yyyy-MM-dd</c>.</summary>
    public string DueDate { get; init; } = "";

    /// <summary>Closing date, <c>yyyy-MM-dd</c>.</summary>
    public string? ClosingDate { get; init; }

    /// <summary>Bill total.</summary>
    public decimal Total { get; init; }

    /// <summary>Minimum payment.</summary>
    public decimal? MinimumPayment { get; init; }

    /// <summary>Payments supplied by the issuer, when available.</summary>
    public IReadOnlyList<CardPayment>? Payments { get; init; }

    /// <summary>Payment status.</summary>
    public FinanceBillStatus Status { get; init; }
}

/// <summary>An investment (<c>finance_investments</c>). Unique key: <see cref="ProviderId"/>.</summary>
public sealed record FinanceInvestmentDocument
{
    /// <summary>The provider's investment id.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>The Pluggy Item it belongs to.</summary>
    public string ItemId { get; init; } = "";

    /// <summary>Name.</summary>
    public string Name { get; init; } = "";

    /// <summary>The provider's type (free text).</summary>
    public string? Type { get; init; }

    /// <summary>Current balance.</summary>
    public decimal Balance { get; init; }

    /// <summary>Pluggy's subtype as sent (<c>STOCK</c>, <c>CDB</c>, <c>TREASURY</c>…). Missing on older imports.</summary>
    public string? Subtype { get; init; }

    /// <summary>The asset's code: a ticker such as <c>PETR4</c>, or a fund's CNPJ.</summary>
    public string? Code { get; init; }

    /// <summary>The asset's ISIN.</summary>
    public string? Isin { get; init; }

    /// <summary>Currency code, normally <c>BRL</c>.</summary>
    public string? Currency { get; init; }

    /// <summary>Number of shares or quotas held.</summary>
    public decimal? Quantity { get; init; }

    /// <summary>Price of one share or quota on <see cref="PriceDate"/>.</summary>
    public decimal? UnitPrice { get; init; }

    /// <summary>The day <see cref="UnitPrice"/> refers to, <c>yyyy-MM-dd</c>.</summary>
    public string? PriceDate { get; init; }

    /// <summary>Gross value, taxes included (Pluggy's <c>amount</c>).</summary>
    public decimal? GrossAmount { get; init; }

    /// <summary>What was originally invested (Pluggy's <c>amountOriginal</c>).</summary>
    public decimal? InvestedAmount { get; init; }

    /// <summary>Gain, negative for a loss (Pluggy's <c>amountProfit</c>; Open Finance does not send it).</summary>
    public decimal? Profit { get; init; }

    /// <summary>Maturity day, <c>yyyy-MM-dd</c>, for fixed income.</summary>
    public string? DueDate { get; init; }
}

/// <summary>What an investment movement was.</summary>
public enum FinanceInvestmentTransactionType
{
    /// <summary>A purchase or application.</summary>
    Buy,

    /// <summary>A sale or withdrawal.</summary>
    Sell,

    /// <summary>Income paid by the asset: dividends, interest on equity, real estate fund rent, coupons.</summary>
    Income,

    /// <summary>A partial return of the principal.</summary>
    Amortization,

    /// <summary>A tax charged on the position.</summary>
    Tax,

    /// <summary>Custody moved between institutions.</summary>
    Transfer,

    /// <summary>Anything else Pluggy may add.</summary>
    Other,
}

/// <summary>
/// A movement of an investment (<c>finance_investment_transactions</c>): a buy, a sale, income… Unique key:
/// <see cref="ProviderId"/>. The provider's description is not stored.
/// </summary>
public sealed record FinanceInvestmentTransactionDocument
{
    /// <summary>The provider's transaction id.</summary>
    public string ProviderId { get; init; } = "";

    /// <summary>The investment it belongs to (<see cref="FinanceInvestmentDocument.ProviderId"/>).</summary>
    public string InvestmentId { get; init; } = "";

    /// <summary>The Pluggy Item it belongs to.</summary>
    public string ItemId { get; init; } = "";

    /// <summary>The day it was made, <c>yyyy-MM-dd</c>.</summary>
    public string Date { get; init; } = "";

    /// <summary>The settlement day, <c>yyyy-MM-dd</c>.</summary>
    public string? TradeDate { get; init; }

    /// <summary>What it was.</summary>
    public FinanceInvestmentTransactionType Type { get; init; }

    /// <summary>Number of shares or quotas.</summary>
    public decimal? Quantity { get; init; }

    /// <summary>Price of one share or quota.</summary>
    public decimal? UnitPrice { get; init; }

    /// <summary>Gross value of the operation.</summary>
    public decimal? Amount { get; init; }

    /// <summary>Value with the expenses.</summary>
    public decimal? NetAmount { get; init; }

    /// <summary>Sum of the fees and taxes the provider itemized (brokerage, exchange, income tax, IOF…).</summary>
    public decimal? Fees { get; init; }
}

/// <summary>
/// A daily snapshot (<c>finance_daily</c>), needed because Open Finance returns no past balance. Unique key: <see cref="Day"/>.
/// </summary>
public sealed record FinanceDailyDocument
{
    /// <summary>The local day, <c>yyyy-MM-dd</c>.</summary>
    public string Day { get; init; } = "";

    /// <summary>Sum of the balances of non-card accounts.</summary>
    public decimal TotalBalance { get; init; }

    /// <summary>Total invested.</summary>
    public decimal Invested { get; init; }

    /// <summary>Amount owed on credit cards.</summary>
    public decimal CardDebt { get; init; }

    /// <summary>Total balance plus invested minus card debt.</summary>
    public decimal NetWorth { get; init; }
}
