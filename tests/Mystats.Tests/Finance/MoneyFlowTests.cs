using Mystats.Data.Documents;
using Mystats.Data.Overview;

namespace Mystats.Tests.Finance;

public sealed class MoneyFlowTests
{
    private static readonly FinanceAccountDocument[] Accounts =
    [
        new() { ProviderId = "bank", Kind = FinanceAccountKind.Checking },
        new() { ProviderId = "other-bank", Kind = FinanceAccountKind.Checking },
        new() { ProviderId = "card", Kind = FinanceAccountKind.CreditCard },
        new() { ProviderId = "other-card", Kind = FinanceAccountKind.CreditCard },
    ];

    private static FinanceTransactionDocument Out(string id, string account, decimal amount, string? category, string date = "2028-03-10") => new()
    {
        ProviderId = id, AccountId = account, Date = date, Amount = amount, Direction = FinanceTransactionDirection.Out, Category = category,
    };

    private static FinanceTransactionDocument In(string id, string account, decimal amount, string? category, string date = "2028-03-10", bool hint = false) =>
        Out(id, account, amount, category, date) with
        {
            Direction = FinanceTransactionDirection.In,
            Card = hint ? new CardTransactionInfo(null, null, null, null, true) : null,
        };

    private static string[] Spending(params FinanceTransactionDocument[] rows)
    {
        MoneyFlow flow = MoneyFlow.Of(rows, Accounts);
        return rows.Where(flow.IsSpending).Select(t => t.ProviderId).ToArray();
    }

    private static string[] Income(params FinanceTransactionDocument[] rows)
    {
        MoneyFlow flow = MoneyFlow.Of(rows, Accounts);
        return rows.Where(flow.IsIncome).Select(t => t.ProviderId).ToArray();
    }

    [Theory]
    [InlineData("Transfers")]
    [InlineData("Transfer - Bank Slip")]
    [InlineData("Groceries")]
    [InlineData(null)]
    public void A_bill_payment_is_told_by_the_credit_on_the_card_whatever_its_category(string? category)
    {
        Assert.Empty(Spending(Out("pay", "bank", 512.34m, category), In("credit", "card", 512.34m, "Shopping", hint: true)));
        Assert.Empty(Spending(Out("pay", "bank", 512.34m, category, "2028-03-07"), In("credit", "card", 512.34m, "Credit card payment")));
        Assert.Equal(["pay"], Spending(Out("pay", "bank", 512.34m, category, "2028-03-06"), In("credit", "card", 512.34m, "Credit card payment")));
        Assert.Equal(["pay"], Spending(Out("pay", "bank", 512.35m, category), In("credit", "card", 512.34m, "Credit card payment")));
    }

    [Fact]
    public void A_card_refund_hides_no_purchase_of_the_same_amount() =>
        Assert.Equal(["shop"], Spending(Out("shop", "bank", 80m, "Shopping"), In("refund", "card", 80m, "Shopping")));

    [Fact]
    public void Each_payment_hides_one_outflow_and_the_likeliest_one()
    {
        Assert.Equal(["market"], Spending(
            Out("market", "bank", 100m, "Groceries"),
            Out("pay", "bank", 100m, "Transfers", "2028-03-09"),
            In("credit", "card", 100m, "Shopping", hint: true)));
        Assert.Empty(Spending(
            Out("pay-1", "bank", 100m, "Transfers"),
            Out("pay-2", "bank", 100m, "Transfers"),
            In("credit-1", "card", 100m, null, hint: true),
            In("credit-2", "other-card", 100m, null, hint: true)));
    }

    [Fact]
    public void A_purchase_on_the_card_is_never_hidden_by_a_payment() =>
        Assert.Equal(["shop"], Spending(Out("shop", "card", 60m, "Shopping"), In("credit", "card", 60m, "Credit card payment")));

    [Fact]
    public void Money_sent_to_oneself_is_told_by_the_account_that_received_it()
    {
        FinanceTransactionDocument sent = Out("sent", "bank", 720m, "Groceries");
        Assert.Empty(Spending(sent, In("got", "other-bank", 720m, "Same person transfer")));
        Assert.Empty(Spending(sent, In("got", "other-bank", 720m, "Same person transfer", "2028-03-11")));
        Assert.Equal(["sent"], Spending(sent, In("got", "other-bank", 720m, "Same person transfer", "2028-03-12")));
        // Received and spent from the same account: two different things.
        Assert.Equal(["sent"], Spending(sent, In("got", "bank", 720m, "Same person transfer")));
    }

    [Fact]
    public void Two_plain_transfers_match_only_on_the_same_day_between_own_accounts()
    {
        FinanceTransactionDocument sent = Out("sent", "bank", 21.4m, "Transfers");
        FinanceTransactionDocument got = In("got", "other-bank", 21.4m, "Transfer - PIX");
        Assert.Empty(Spending(sent, got));
        Assert.Empty(Income(sent, got));
        Assert.Equal(["sent"], Spending(sent, got with { Date = "2028-03-11" }));
        Assert.Equal(["sent"], Spending(sent, got with { Category = "Salary" }));
        Assert.Equal(["sent"], Spending(sent with { Category = "Rent" }, got));
    }

    [Fact]
    public void A_recognized_transfer_is_matched_before_a_purchase_of_the_same_amount() =>
        Assert.Equal(["rent"], Spending(
            Out("rent", "bank", 700m, "Rent"),
            Out("sent", "bank", 700m, "Same person transfer"),
            In("got", "other-bank", 700m, "Same person transfer")));

    [Fact]
    public void Money_put_aside_is_not_spending_and_taking_it_back_is_not_income()
    {
        Assert.Empty(Spending(Out("apply", "bank", 1500m, "Investments")));
        Assert.Equal(["dividend", "salary"], Income(
            In("redeem", "bank", 300m, "Automatic investment"),
            In("dividend", "bank", 12m, "Proceeds interests and dividends"),
            In("salary", "bank", 5000m, "Salary"),
            In("refund", "card", 40m, "Shopping")));
    }

    [Fact]
    public void An_account_that_is_not_known_still_counts() =>
        Assert.Equal(["x"], Spending(Out("x", "gone", 10m, "Shopping")));
}
