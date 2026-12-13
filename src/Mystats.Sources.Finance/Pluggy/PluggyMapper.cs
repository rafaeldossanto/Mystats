using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Sources.Finance.Pluggy;

/// <summary>How Mystats reads an item's status.</summary>
internal enum PluggyItemState
{
    /// <summary>Last sync finished; data is ready to read.</summary>
    Ready,

    /// <summary>Pluggy is collecting data right now; what it has is readable and nothing is wrong.</summary>
    Updating,

    /// <summary>The user has to act: log in again, approve at the bank, renew the consent.</summary>
    NeedsUserAction,

    /// <summary>The last sync failed on Pluggy's side, or the item is outdated.</summary>
    Failed,
}

/// <summary>
/// Pluggy JSON to Mystats documents. Two decisions live here and nowhere else: the sign convention and how a Pluggy
/// timestamp becomes a calendar date (<see cref="PluggyDates"/>). Translated from the Wallet's <c>PluggyMapper</c>.
/// Amounts are rounded to the cent, half to even, like the Wallet's <c>Money</c>.
/// </summary>
internal static partial class PluggyMapper
{
    private const string DefaultCurrency = "BRL";

    /// <summary>The Wallet's reading of Pluggy's item status.</summary>
    public static PluggyItemState ToItemState(string? status) => status switch
    {
        "UPDATED" => PluggyItemState.Ready,
        "UPDATING" or "MERGING" => PluggyItemState.Updating,
        "WAITING_USER_INPUT" or "WAITING_USER_ACTION" or "LOGIN_ERROR" => PluggyItemState.NeedsUserAction,
        _ => PluggyItemState.Failed,
    };

    /// <summary>
    /// The institution name: the real bank behind a Meu Pluggy item when the accounts reveal it, otherwise the connector's
    /// name.
    /// </summary>
    public static string InstitutionOf(PluggyItem item, IReadOnlyList<PluggyAccount> accounts)
    {
        string? bank = item.Connector?.Id == MeuPluggyInstitutions.ConnectorId ? MeuPluggyInstitutions.Resolve(accounts) : null;
        return bank ?? item.Connector?.Name ?? "";
    }

    /// <summary>Maps an account; <c>null</c> when it has no id.</summary>
    public static FinanceAccountDocument? ToAccount(PluggyAccount account, string itemId, string institution, DateTimeOffset readAt)
    {
        if (string.IsNullOrEmpty(account.Id))
        {
            return null;
        }

        FinanceAccountKind kind = ToAccountKind(account.Type, account.Subtype);
        PluggyCreditData? credit = kind == FinanceAccountKind.CreditCard ? account.CreditData : null;
        return new FinanceAccountDocument
        {
            ProviderId = account.Id,
            ItemId = itemId,
            Institution = institution,
            Name = account.Name ?? account.MarketingName ?? "",
            Kind = kind,
            Currency = account.CurrencyCode ?? DefaultCurrency,
            Balance = Round(account.Balance ?? 0m),
            CreditLimit = RoundOrNull(credit?.CreditLimit),
            AvailableCredit = RoundOrNull(credit?.AvailableCreditLimit),
            UpdatedAt = readAt,
        };
    }

    /// <summary>A credit card is <c>CREDIT</c> or <c>CREDIT_CARD</c>; for the rest the subtype decides.</summary>
    public static FinanceAccountKind ToAccountKind(string? type, string? subtype)
    {
        if (type == "CREDIT" || subtype == "CREDIT_CARD")
        {
            return FinanceAccountKind.CreditCard;
        }

        return subtype switch
        {
            "CHECKING_ACCOUNT" => FinanceAccountKind.Checking,
            "SAVINGS_ACCOUNT" => FinanceAccountKind.Savings,
            _ => FinanceAccountKind.Other,
        };
    }

    /// <summary>
    /// Maps a transaction: the amount is always positive and the direction carries the sign. <c>null</c> when it has no id or
    /// no date, because it could not be stored.
    /// </summary>
    public static FinanceTransactionData? ToTransaction(PluggyTransaction transaction, string accountId, FinanceAccountKind accountKind)
    {
        DateOnly? date = PluggyDates.ToLocalDate(transaction.Date);
        if (string.IsNullOrEmpty(transaction.Id) || date is null)
        {
            return null;
        }

        decimal amount = transaction.Amount ?? 0m;
        string? merchant = transaction.Merchant?.Name ?? transaction.Merchant?.BusinessName;
        return new FinanceTransactionData
        {
            ProviderId = transaction.Id,
            AccountId = accountId,
            Date = Mystats.Core.Collection.DayKey.ToText(date.Value),
            Amount = Math.Abs(Round(amount)),
            Direction = ToDirection(transaction.Type, amount, accountKind),
            Description = transaction.Description ?? "",
            Merchant = string.IsNullOrWhiteSpace(merchant) ? null : merchant,
            Category = transaction.Category,
            Card = accountKind == FinanceAccountKind.CreditCard ? CardInfo(transaction) : null,
            Status = transaction.Status == "PENDING" ? FinanceTransactionStatus.Pending : FinanceTransactionStatus.Posted,
        };
    }

    private static CardTransactionInfo CardInfo(PluggyTransaction transaction)
    {
        PluggyCardMetadata? metadata = transaction.CreditCardMetadata;
        DateOnly? purchase = PluggyDates.ToLocalDate(metadata?.PurchaseDate);
        string text = (transaction.Description ?? "").Trim().ToUpperInvariant();
        // A hint alone never suppresses a credit. The issuer's payment or the previous bill must also match.
        bool payment = transaction.Amount < 0 && !text.Contains("ESTORNO") && !text.Contains("REFUND")
            && !text.Contains("DEVOLU") && !text.Contains("REEMBOLSO")
            && (text.Contains("PAGAMENTO") || text.Contains("PGTO") || text.Contains("PAGTO")
                || text.Contains("PAG FATURA") || text.Contains("PAG. RECEB") || text.Contains("PAYMENT RECEIVED"));
        int? number = metadata?.InstallmentNumber;
        int? count = metadata?.TotalInstallments;
        if ((number is null || count is null) && InstallmentFromText(text) is { } fromText)
        {
            (number, count) = fromText;
        }

        return new CardTransactionInfo(metadata?.BillId, purchase?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            number, count, payment);
    }

    /// <summary>
    /// Some issuers send no installment fields and only write "PARCELA 3/10" or "PARC 03/10" in the description. Only the
    /// "PARC" prefix counts: a bare "05/12" at the end of a description is as likely to be a date.
    /// </summary>
    internal static (int Number, int Count)? InstallmentFromText(string upperText)
    {
        System.Text.RegularExpressions.Match match = InstallmentPattern().Match(upperText);
        if (!match.Success)
        {
            return null;
        }

        int number = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        int count = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        return number >= 1 && count > 1 && number <= count ? (number, count) : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\bPARC(?:ELA)?\.?\s*(\d{1,2})\s*(?:/|DE)\s*(\d{1,2})\b")]
    private static partial System.Text.RegularExpressions.Regex InstallmentPattern();

    /// <summary>
    /// Checking and savings: <c>type</c> is reliable (DEBIT out, CREDIT in). Credit cards: a positive amount is a new charge
    /// and a negative one is a payment or refund, so the sign decides (the opposite of the checking convention).
    /// </summary>
    public static FinanceTransactionDirection ToDirection(string? type, decimal amount, FinanceAccountKind accountKind)
    {
        if (accountKind == FinanceAccountKind.CreditCard)
        {
            return amount < 0 ? FinanceTransactionDirection.In : FinanceTransactionDirection.Out;
        }

        return type switch
        {
            "CREDIT" => FinanceTransactionDirection.In,
            "DEBIT" => FinanceTransactionDirection.Out,
            _ => amount < 0 ? FinanceTransactionDirection.Out : FinanceTransactionDirection.In,
        };
    }

    /// <summary>
    /// Maps a card bill; <c>null</c> when it has no id or no due date. Pluggy tells nothing about payment, so a bill whose due
    /// date has not passed is <see cref="FinanceBillStatus.Closed"/> (waiting for payment) and an older one is
    /// <see cref="FinanceBillStatus.Paid"/>: the card's balance shows what is really owed.
    /// </summary>
    public static FinanceBillDocument? ToBill(PluggyBill bill, string accountId, DateOnly today)
    {
        DateOnly? due = PluggyDates.ToLocalDate(bill.DueDate);
        if (string.IsNullOrEmpty(bill.Id) || due is null)
        {
            return null;
        }

        DateOnly? closing = PluggyDates.ToLocalDate(bill.BillClosingDate);
        return new FinanceBillDocument
        {
            ProviderId = bill.Id,
            AccountId = accountId,
            DueDate = Mystats.Core.Collection.DayKey.ToText(due.Value),
            ClosingDate = closing is null ? null : Mystats.Core.Collection.DayKey.ToText(closing.Value),
            Total = Round(bill.TotalAmount ?? 0m),
            MinimumPayment = RoundOrNull(bill.MinimumPaymentAmount),
            Payments = bill.Payments?
                .Select(p => (Day: PluggyDates.ToLocalDate(p.PaymentDate), p.Amount))
                .Where(p => p.Day.HasValue && p.Amount.HasValue)
                .Select(p => new CardPayment(Mystats.Core.Collection.DayKey.ToText(p.Day!.Value), Math.Abs(Round(p.Amount!.Value))))
                .ToList(),
            Status = due.Value >= today ? FinanceBillStatus.Closed : FinanceBillStatus.Paid,
        };
    }

    /// <summary>
    /// Maps an investment; <c>null</c> when it has no id. A fully withdrawn position keeps its row with a zero balance, so it
    /// stops counting instead of carrying its old value forward (the Wallet closes it).
    /// </summary>
    public static FinanceInvestmentDocument? ToInvestment(PluggyInvestment investment, string itemId)
    {
        if (string.IsNullOrEmpty(investment.Id))
        {
            return null;
        }

        bool withdrawn = investment.Status == "TOTAL_WITHDRAWAL";
        return new FinanceInvestmentDocument
        {
            ProviderId = investment.Id,
            ItemId = itemId,
            Name = investment.Name ?? "",
            Type = ToInvestmentKind(investment.Type, investment.Subtype),
            Balance = withdrawn ? 0m : Round(investment.Balance ?? 0m),
            Subtype = Blank(investment.Subtype),
            Code = Blank(investment.Code),
            Isin = Blank(investment.Isin),
            Currency = Blank(investment.CurrencyCode),
            Quantity = withdrawn ? 0m : investment.Quantity,
            UnitPrice = investment.Value,
            PriceDate = DayText(investment.Date),
            GrossAmount = RoundOrNull(investment.Amount),
            InvestedAmount = RoundOrNull(investment.AmountOriginal),
            Profit = RoundOrNull(investment.AmountProfit),
            DueDate = DayText(investment.DueDate),
        };
    }

    /// <summary>
    /// Maps an investment movement; <c>null</c> without an id or a date. Quantities and prices keep every decimal (fund quotas
    /// have six or more); amounts are positive, rounded to the cent, and the type says which way the money went.
    /// </summary>
    public static FinanceInvestmentTransactionDocument? ToInvestmentTransaction(
        PluggyInvestmentTransaction transaction, string investmentId, string itemId)
    {
        string? day = DayText(transaction.Date);
        if (string.IsNullOrEmpty(transaction.Id) || day is null)
        {
            return null;
        }

        decimal[] fees = transaction.Expenses?.Values.OfType<decimal>().Select(Math.Abs).ToArray() ?? [];
        return new FinanceInvestmentTransactionDocument
        {
            ProviderId = transaction.Id,
            InvestmentId = investmentId,
            ItemId = itemId,
            Date = day,
            TradeDate = DayText(transaction.TradeDate),
            Type = transaction.Type switch
            {
                "BUY" => FinanceInvestmentTransactionType.Buy,
                "SELL" => FinanceInvestmentTransactionType.Sell,
                "INTEREST" => FinanceInvestmentTransactionType.Income,
                "AMORTIZATION" => FinanceInvestmentTransactionType.Amortization,
                "TAX" => FinanceInvestmentTransactionType.Tax,
                "TRANSFER" => FinanceInvestmentTransactionType.Transfer,
                _ => FinanceInvestmentTransactionType.Other,
            },
            Quantity = transaction.Quantity is { } quantity ? Math.Abs(quantity) : null,
            UnitPrice = transaction.Value is { } value ? Math.Abs(value) : null,
            Amount = transaction.Amount is { } amount ? Round(Math.Abs(amount)) : null,
            NetAmount = transaction.NetAmount is { } net ? Round(Math.Abs(net)) : null,
            Fees = fees.Length == 0 ? null : Round(fees.Sum()),
        };
    }

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static string? DayText(DateTimeOffset? instant) =>
        PluggyDates.ToLocalDate(instant) is { } day ? Mystats.Core.Collection.DayKey.ToText(day) : null;

    /// <summary>The Wallet's investment kinds, as text: <c>Treasury</c>, <c>Retirement</c>, <c>FixedIncome</c>, <c>Fund</c>, <c>Equity</c> or <c>Other</c>.</summary>
    public static string ToInvestmentKind(string? type, string? subtype)
    {
        if (subtype == "TREASURY")
        {
            return "Treasury";
        }

        if (subtype == "RETIREMENT")
        {
            return "Retirement";
        }

        return type switch
        {
            "FIXED_INCOME" => "FixedIncome",
            "MUTUAL_FUND" => "Fund",
            "EQUITY" or "ETF" => "Equity",
            _ => "Other",
        };
    }

    private static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.ToEven);

    private static decimal? RoundOrNull(decimal? value) => value is null ? null : Round(value.Value);
}
