using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Overview;

namespace Mystats.Tests.Finance;

public sealed class InvestmentRulesTests
{
    private static InvestmentMove Move(string date, InvestmentMoveKind kind, decimal? quantity, decimal? price = null, decimal? amount = null, decimal? fees = null) =>
        new("inv-1", "Ação Exemplo", "EXMP3", date, kind, quantity, price, amount, fees);

    [Fact]
    public void Buys_add_their_value_and_fees_and_a_sale_keeps_the_average()
    {
        InvestmentMove[] moves =
        [
            Move("2026-01-10", InvestmentMoveKind.Buy, 10m, 10m, 100m, 2m),
            Move("2026-02-10", InvestmentMoveKind.Buy, 10m, 12m, null, 0m),
            Move("2026-03-10", InvestmentMoveKind.Sell, 5m, 15m, 75m),
            Move("2026-03-20", InvestmentMoveKind.Income, null, null, 4m),
        ];

        // (100 + 2 + 10 × 12) / 20 = 11.10; selling 5 leaves 15 at the same average.
        Assert.Equal(11.10m, InvestmentRules.AveragePrice(moves));
        // Order does not matter: they are sorted by day.
        Assert.Equal(11.10m, InvestmentRules.AveragePrice(moves.Reverse()));
    }

    [Fact]
    public void A_buy_after_selling_everything_starts_again()
    {
        Assert.Equal(20m, InvestmentRules.AveragePrice(
        [
            Move("2026-01-10", InvestmentMoveKind.Buy, 4m, 10m),
            Move("2026-01-20", InvestmentMoveKind.Sell, 4m, 12m),
            Move("2026-02-10", InvestmentMoveKind.Buy, 2m, 20m),
        ]));
    }

    [Fact]
    public void Without_a_usable_buy_or_with_nothing_left_there_is_no_average()
    {
        Assert.Null(InvestmentRules.AveragePrice([]));
        Assert.Null(InvestmentRules.AveragePrice([Move("2026-01-10", InvestmentMoveKind.Buy, null, null, 100m)]));
        Assert.Null(InvestmentRules.AveragePrice([Move("2026-01-10", InvestmentMoveKind.Buy, 3m)]));
        Assert.Null(InvestmentRules.AveragePrice(
            [Move("2026-01-10", InvestmentMoveKind.Buy, 3m, 10m), Move("2026-01-11", InvestmentMoveKind.Sell, 5m, 11m)]));
    }

    [Fact]
    public void Positions_keep_what_is_held_with_the_average_of_their_own_movements()
    {
        FinanceInvestmentDocument[] investments =
        [
            new() { ProviderId = "inv-1", Name = "Ação Exemplo", Code = "EXMP3", Balance = 120m, Quantity = 10m, UnitPrice = 12m },
            new() { ProviderId = "inv-2", Name = "CDB Exemplo", Balance = 500m },
            new() { ProviderId = "inv-3", Name = "Fundo Resgatado", Balance = 0m, Quantity = 0m },
        ];
        FinanceInvestmentTransactionDocument[] movements =
        [
            new() { ProviderId = "t1", InvestmentId = "inv-1", Date = "2026-01-10", Type = FinanceInvestmentTransactionType.Buy, Quantity = 10m, UnitPrice = 9m, Amount = 90m },
            new() { ProviderId = "t2", InvestmentId = "inv-3", Date = "2026-01-11", Type = FinanceInvestmentTransactionType.Buy, Quantity = 1m, Amount = 50m },
        ];

        IReadOnlyList<InvestmentPosition> positions = InvestmentViews.Positions(investments, movements);

        Assert.Equal(["inv-2", "inv-1"], positions.Select(p => p.InvestmentId));
        Assert.Equal(9m, positions[1].AveragePrice);
        Assert.Null(positions[0].AveragePrice);
        InvestmentMove move = InvestmentViews.Moves(investments, movements)[0];
        Assert.Equal(("Fundo Resgatado", "2026-01-11"), (move.Name, move.Date));
        Assert.Equal("Compra", InvestmentRules.Label(InvestmentMoveKind.Buy));
    }
}
