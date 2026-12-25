using Microsoft.Extensions.Time.Testing;
using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Overview;

namespace Mystats.Tests.Finance;

public sealed class CardBillForecastTests
{
    private static readonly DateTimeOffset Now = new(2028, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static readonly FinanceBillDocument Last = new()
    {
        AccountId = "card", ProviderId = "closed", DueDate = "2028-12-08", ClosingDate = "2028-11-28",
        Status = FinanceBillStatus.Paid, Total = 450m,
    };

    private static readonly FinanceAccountDocument Card = new()
    {
        ProviderId = "card", Kind = FinanceAccountKind.CreditCard, UpdatedAt = Now, CardSourceAt = Now.AddHours(-6),
        Balance = 950.24m, CreditLimit = 2000m, AvailableCredit = 1049.76m,
    };

    private static FinanceTransactionDocument Charge(string id, decimal amount, int? number = null, int? count = null,
        string? purchase = null, bool previous = false) => new()
    {
        ProviderId = id, AccountId = "card", Amount = amount, Direction = FinanceTransactionDirection.Out,
        Date = previous ? "2028-11-11" : "2028-12-10",
        Card = new CardTransactionInfo(previous ? "closed" : null, purchase, number, count, false),
    };

    private static readonly FinanceTransactionDocument Payment = Charge("payment", 450m) with
    {
        Direction = FinanceTransactionDirection.In, Status = FinanceTransactionStatus.Pending,
        Card = new CardTransactionInfo(null, null, null, null, true),
    };

    private static OpenCardBill Estimate(IEnumerable<FinanceTransactionDocument> rows,
        FinanceAccountDocument? card = null, FinanceBillDocument? bill = null, DateTimeOffset? now = null)
    {
        FinanceBillDocument[] bills = [bill ?? Last];
        OpenCycle cycle = CardBillCycles.OpenCycleAfter(bills)!.Value;
        return CardBillCycles.Forecast(cycle, card ?? Card, bills, rows, new FakeTimeProvider(now ?? Now));
    }

    [Fact]
    public void Only_later_installments_leave_the_balance_and_no_projected_amount_is_added_twice()
    {
        OpenCardBill bill = Estimate([
            Payment, Charge("debit", 350m),
            Charge("final", 81.71m, 3, 4, "2028-08-11", true),
            Charge("long", 54.03m, 2, 7, "2028-10-10", true),
            Charge("short", 40.01m, 1, 4, "2028-11-01", true),
            Charge("finished", 70m, 3, 3, "2028-09-11", true),
        ]);
        Assert.Equal("2029-01-08", bill.EstimatedDueDate);
        Assert.Equal(654.10m, bill.Total);
        BillForecast f = Assert.IsType<BillForecast>(bill.Forecast);
        Assert.True(f.UsesBalance);
        Assert.Equal(175.75m, f.ProjectedInstallments);
        Assert.Equal(296.14m, f.LaterInstallments);
        Assert.Equal([new("2029-02", 94.04m), new("2029-03", 94.04m), new("2029-04", 54.03m), new("2029-05", 54.03m)],
            f.LaterInstallmentsByMonth);
        Assert.Equal(128.35m, f.Difference);
        Assert.Equal(350m, f.NetCharges);
    }

    [Fact]
    public void Posted_installment_wins_even_with_different_cents_and_future_rows_do_not_count()
    {
        var prior = Charge("old", 61.04m, 1, 6, "2028-11-03", true);
        var current = Charge("current", 61.02m, 2, 6, "2028-11-03");
        OpenCardBill bill = Estimate([
            prior, current, current, Payment,
            Charge("future", 61.02m, 3, 6, "2028-11-03") with { Date = "2028-12-24" },
            Charge("other", 200m) with { AccountId = "other" },
            Charge("older", 400m) with { Card = prior.Card! with { InstallmentNumber = null } },
        ]);
        Assert.Equal(0m, bill.Forecast!.ProjectedInstallments);
        Assert.Equal(244.08m, bill.Forecast.LaterInstallments);
        Assert.Equal([new("2029-02", 61.02m), new("2029-03", 61.02m), new("2029-04", 61.02m), new("2029-05", 61.02m)],
            bill.Forecast.LaterInstallmentsByMonth);
        Assert.Equal(61.02m, bill.Forecast.NetCharges);
        Assert.Equal(706.16m, bill.Total);
        Assert.Equal(1, bill.PurchaseCount);
    }

    [Fact]
    public void Separate_purchases_on_the_same_day_survive_one_matching_posting()
    {
        var prior = Charge("a", 50m, 2, 4, "2028-10-01", true);
        var bill = Estimate([prior, prior with { ProviderId = "b" },
            Charge("new", 50m, 3, 4, "2028-10-01")], Card with { CardSourceAt = null });
        Assert.Equal(100m, bill.Total);
        Assert.Equal(50m, bill.Forecast!.ProjectedInstallments);
        Assert.Equal(100m, bill.Forecast.LaterInstallments);
    }

    [Fact]
    public void A_posted_and_a_projected_plan_share_the_months_and_the_last_installment_adds_none()
    {
        OpenCardBill bill = Estimate([
            Charge("posted", 30m, 1, 3, "2028-12-10"),
            Charge("projected", 20m, 1, 3, "2028-11-05", true),
            Charge("last", 90m, 2, 3, "2028-10-05", true),
        ], Card with { CardSourceAt = null });
        Assert.Equal([new("2029-02", 50m), new("2029-03", 30m)], bill.Forecast!.LaterInstallmentsByMonth);
        Assert.Equal(80m, bill.Forecast.LaterInstallments);
        Assert.Empty(Estimate([Charge("sale", 25m)]).Forecast!.LaterInstallmentsByMonth);
    }

    [Fact]
    public void A_bill_due_on_the_31st_names_every_following_month_once()
    {
        FinanceBillDocument last = Last with { DueDate = "2028-12-31", ClosingDate = "2028-12-21" };
        OpenCardBill bill = Estimate([Charge("plan", 10m, 1, 4, "2028-12-22") with { Date = "2028-12-22" }],
            bill: last, now: new DateTimeOffset(2028, 12, 23, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal("2029-01-31", bill.EstimatedDueDate);
        Assert.Equal(["2029-02", "2029-03", "2029-04"], bill.Forecast!.LaterInstallmentsByMonth.Select(m => m.Month));
    }

    // The bill closed on 2028-11-28 with 450.
    private static FinanceTransactionDocument OnClosingDay(decimal amount, int? number = null, int? count = null, string? billId = null) =>
        Charge("closing-day", amount, number, count) with { Date = "2028-11-28", Card = new CardTransactionInfo(billId, null, number, count, false) };

    [Theory]
    [InlineData(FinanceBillStatus.Closed, 457.25)]
    [InlineData(FinanceBillStatus.Paid, 7.25)]
    [InlineData(FinanceBillStatus.Paid, 777)]
    public void A_purchase_on_the_closing_day_goes_to_the_open_bill(FinanceBillStatus status, double balance)
    {
        OpenCardBill bill = Estimate(
            [OnClosingDay(7.25m), Charge("earlier", 400m, previous: true)],
            Card with { Balance = (decimal)balance, AvailableCredit = null }, Last with { Status = status });
        Assert.Equal(7.25m, bill.Total);
        Assert.Equal(1, bill.PurchaseCount);
        Assert.Equal("2028-11-29", bill.CycleStart);
    }

    [Fact]
    public void A_purchase_on_the_closing_day_stays_in_the_closed_bill_when_the_bank_or_the_figures_say_so()
    {
        FinanceAccountDocument unclear = Card with { Balance = 777m, AvailableCredit = null };
        FinanceTransactionDocument earlier = Charge("earlier", 400m, previous: true);
        FinanceTransactionDocument sale = Charge("sale", 20m);
        FinanceBillDocument unpaid = Last with { Status = FinanceBillStatus.Closed };

        // Linked to it, needed to reach its total, or nothing else is owed.
        Assert.Equal(20m, Estimate([OnClosingDay(7.25m, billId: "closed"), earlier, sale], unclear).Total);
        Assert.Equal(20m, Estimate([OnClosingDay(50m), earlier, sale], unclear).Total);
        Assert.Equal(20m, Estimate([OnClosingDay(7.25m), earlier, sale], unclear with { Balance = 470m }, unpaid).Total);
        Assert.Equal(20m, Estimate([OnClosingDay(7.25m), earlier, sale], unclear with { Balance = 20m }).Total);
    }

    [Fact]
    public void A_plan_bought_on_the_closing_day_starts_in_the_open_bill_and_an_older_one_does_not_move()
    {
        FinanceAccountDocument unclear = Card with { Balance = 777m, AvailableCredit = null };

        OpenCardBill bought = Estimate([OnClosingDay(30m, 1, 3)], unclear);
        Assert.Equal(30m, bought.Total);
        Assert.Equal(0m, bought.Forecast!.ProjectedInstallments);
        Assert.Equal([new("2029-02", 30m), new("2029-03", 30m)], bought.Forecast.LaterInstallmentsByMonth);

        OpenCardBill running = Estimate([OnClosingDay(30m, 2, 3)], unclear);
        Assert.Equal(30m, running.Total);
        Assert.Equal(30m, running.Forecast!.ProjectedInstallments);
        Assert.Empty(running.Forecast.LaterInstallmentsByMonth);
    }

    [Fact]
    public void A_payment_on_the_closing_day_is_never_a_refund_of_the_open_bill()
    {
        FinanceTransactionDocument paid = OnClosingDay(200m) with
        {
            Direction = FinanceTransactionDirection.In, Card = new CardTransactionInfo(null, null, null, null, true),
        };
        Assert.Equal(20m, Estimate([paid, Charge("sale", 20m)], Card with { Balance = 777m, AvailableCredit = null }).Total);
    }

    [Fact]
    public void A_matching_refund_is_not_a_payment_and_a_partial_payment_requires_evidence()
    {
        var refund = Charge("refund", 450m) with { Direction = FinanceTransactionDirection.In };
        var partial = Payment with { Amount = 80m };
        var bill = Last with { Payments = [new CardPayment(partial.Date, 80m)] };
        var result = Estimate([Charge("sale", 500m), refund, partial], bill: bill);
        Assert.Equal(50m, result.Total);
        Assert.False(result.Forecast!.UsesBalance);
        Assert.Equal(-30m, Estimate([Charge("sale", 500m), refund, partial]).Total);
    }

    [Fact]
    public void Never_use_an_unverified_stale_or_out_of_cycle_balance()
    {
        FinanceTransactionDocument[] rows = [Payment, Charge("p", 25m), Charge("prev", 12.34m, 2, 3, "2028-10-11", true)];
        foreach (var account in new[] { Card with { CardSourceAt = null }, Card with { CardSourceAt = Now.AddDays(-5) },
            Card with { AvailableCredit = null }, Card with { AvailableCredit = 10m }, Card with { Currency = "USD" } })
        {
            Assert.Equal(37.34m, Estimate(rows, account).Total);
        }

        Assert.True(Estimate(rows, now: Now.AddMonths(1)).Forecast!.IsStale);
        Assert.Equal(37.34m, Estimate(rows, bill: Last with { Status = FinanceBillStatus.Overdue }).Total);
        Assert.Equal(37.34m, Estimate(rows, bill: Last with { Status = FinanceBillStatus.Closed }).Total);
        Assert.Equal(25m, Estimate([Charge("p", 25m)]).Total);
    }
}
