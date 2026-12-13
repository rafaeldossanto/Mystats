using Mystats.Core.Overview;
using Mystats.Data.Documents;

namespace Mystats.Data.Overview;

/// <summary>Turns the stored investments and their movements into what the screen and the MCP server show.</summary>
public static class InvestmentViews
{
    /// <summary>
    /// The investments still held (a balance or a quantity above zero), largest balance first, each with the average price
    /// of its own movements.
    /// </summary>
    public static IReadOnlyList<InvestmentPosition> Positions(
        IEnumerable<FinanceInvestmentDocument> investments, IEnumerable<FinanceInvestmentTransactionDocument> transactions)
    {
        ArgumentNullException.ThrowIfNull(investments);
        ArgumentNullException.ThrowIfNull(transactions);
        List<FinanceInvestmentDocument> held = investments.Where(i => i.Balance > 0 || i.Quantity > 0).ToList();
        ILookup<string, InvestmentMove> moves = Moves(held, transactions).ToLookup(m => m.InvestmentId, StringComparer.Ordinal);
        return held
            .OrderByDescending(i => i.Balance).ThenBy(i => i.Name, StringComparer.Ordinal)
            .Select(i => Position(i, InvestmentRules.AveragePrice(moves[i.ProviderId])))
            .ToList();
    }

    /// <summary>One investment for the screen, with the given average price.</summary>
    public static InvestmentPosition Position(FinanceInvestmentDocument investment, decimal? averagePrice)
    {
        ArgumentNullException.ThrowIfNull(investment);
        return new InvestmentPosition(
            investment.ProviderId, investment.Name, investment.Type, investment.Subtype, investment.Code, investment.Balance,
            investment.Quantity, investment.UnitPrice, investment.PriceDate, investment.InvestedAmount, investment.Profit,
            averagePrice, investment.DueDate);
    }

    /// <summary>The movements named after their investment, newest first. A movement of an unknown investment keeps its id as the name.</summary>
    public static IReadOnlyList<InvestmentMove> Moves(
        IEnumerable<FinanceInvestmentDocument> investments, IEnumerable<FinanceInvestmentTransactionDocument> transactions)
    {
        ArgumentNullException.ThrowIfNull(investments);
        ArgumentNullException.ThrowIfNull(transactions);
        Dictionary<string, FinanceInvestmentDocument> byId = investments
            .GroupBy(i => i.ProviderId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        return transactions
            .Where(t => byId.Count == 0 || byId.ContainsKey(t.InvestmentId))
            .OrderByDescending(t => t.Date, StringComparer.Ordinal).ThenBy(t => t.ProviderId, StringComparer.Ordinal)
            .Select(t =>
            {
                byId.TryGetValue(t.InvestmentId, out FinanceInvestmentDocument? investment);
                return new InvestmentMove(t.InvestmentId, investment?.Name ?? t.InvestmentId, investment?.Code, t.Date, Kind(t.Type),
                    t.Quantity, t.UnitPrice, t.Amount, t.Fees, t.NetAmount);
            })
            .ToList();
    }

    /// <summary>The stored type as the Core kind.</summary>
    public static InvestmentMoveKind Kind(FinanceInvestmentTransactionType type) => type switch
    {
        FinanceInvestmentTransactionType.Buy => InvestmentMoveKind.Buy,
        FinanceInvestmentTransactionType.Sell => InvestmentMoveKind.Sell,
        FinanceInvestmentTransactionType.Income => InvestmentMoveKind.Income,
        FinanceInvestmentTransactionType.Amortization => InvestmentMoveKind.Amortization,
        FinanceInvestmentTransactionType.Tax => InvestmentMoveKind.Tax,
        FinanceInvestmentTransactionType.Transfer => InvestmentMoveKind.Transfer,
        _ => InvestmentMoveKind.Other,
    };
}
