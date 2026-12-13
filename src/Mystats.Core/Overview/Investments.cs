namespace Mystats.Core.Overview;

/// <summary>What an investment movement was.</summary>
public enum InvestmentMoveKind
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

    /// <summary>Anything else.</summary>
    Other,
}

/// <summary>One investment as the broker reports it, with the average price worked out from its buys and sales.</summary>
/// <param name="InvestmentId">The provider's investment id.</param>
/// <param name="Name">Name.</param>
/// <param name="Kind">The app's kind: <c>Treasury</c>, <c>Retirement</c>, <c>FixedIncome</c>, <c>Fund</c>, <c>Equity</c> or <c>Other</c>.</param>
/// <param name="Subtype">The provider's subtype (<c>STOCK</c>, <c>CDB</c>…), or <c>null</c>.</param>
/// <param name="Code">Ticker or fund CNPJ, or <c>null</c>.</param>
/// <param name="Balance">Current net balance.</param>
/// <param name="Quantity">Shares or quotas held, or <c>null</c> when the broker does not say.</param>
/// <param name="UnitPrice">Price of one share or quota on <paramref name="PriceDate"/>, or <c>null</c>.</param>
/// <param name="PriceDate">The day of <paramref name="UnitPrice"/>, <c>yyyy-MM-dd</c>, or <c>null</c>.</param>
/// <param name="InvestedAmount">What was originally invested, or <c>null</c>.</param>
/// <param name="Profit">Gain (negative for a loss) as the broker reports it, or <c>null</c>.</param>
/// <param name="AveragePrice">Average cost of one share from the stored movements (<see cref="InvestmentRules.AveragePrice"/>), or <c>null</c>.</param>
/// <param name="DueDate">Maturity, <c>yyyy-MM-dd</c>, or <c>null</c>.</param>
public sealed record InvestmentPosition(
    string InvestmentId,
    string Name,
    string? Kind,
    string? Subtype,
    string? Code,
    decimal Balance,
    decimal? Quantity,
    decimal? UnitPrice,
    string? PriceDate,
    decimal? InvestedAmount,
    decimal? Profit,
    decimal? AveragePrice,
    string? DueDate);

/// <summary>One movement of an investment.</summary>
/// <param name="InvestmentId">The investment it belongs to.</param>
/// <param name="Name">The investment's name.</param>
/// <param name="Code">The investment's ticker or CNPJ, or <c>null</c>.</param>
/// <param name="Date">The day it was made, <c>yyyy-MM-dd</c>.</param>
/// <param name="Kind">What it was.</param>
/// <param name="Quantity">Shares or quotas, or <c>null</c>.</param>
/// <param name="UnitPrice">Price of one share or quota, or <c>null</c>.</param>
/// <param name="Amount">Gross value, positive, or <c>null</c>.</param>
/// <param name="Fees">Fees and taxes itemized by the broker, or <c>null</c>.</param>
/// <param name="NetAmount">Value with the expenses, or <c>null</c>.</param>
public sealed record InvestmentMove(
    string InvestmentId,
    string Name,
    string? Code,
    string Date,
    InvestmentMoveKind Kind,
    decimal? Quantity,
    decimal? UnitPrice,
    decimal? Amount,
    decimal? Fees,
    decimal? NetAmount = null);

/// <summary>Pure rules over investment movements.</summary>
public static class InvestmentRules
{
    /// <summary>
    /// The average cost of one share, as the Receita Federal counts it: each buy adds its value plus its fees and its
    /// quantity; a sale takes shares out at the average cost, which it does not change. <c>null</c> when no buy has a quantity
    /// and a value, or when nothing is left. Movements of other kinds are ignored. Several investments are not told apart:
    /// pass the movements of one.
    /// </summary>
    public static decimal? AveragePrice(IEnumerable<InvestmentMove> moves)
    {
        ArgumentNullException.ThrowIfNull(moves);
        decimal quantity = 0m;
        decimal cost = 0m;
        foreach (InvestmentMove move in moves.OrderBy(m => m.Date, StringComparer.Ordinal))
        {
            if (move.Quantity is not { } q || q <= 0)
            {
                continue;
            }

            if (move.Kind == InvestmentMoveKind.Buy)
            {
                decimal? value = move.Amount ?? (move.UnitPrice is { } price ? price * q : null);
                if (value is null)
                {
                    return null;
                }

                cost += value.Value + (move.Fees ?? 0m);
                quantity += q;
            }
            else if (move.Kind == InvestmentMoveKind.Sell && quantity > 0)
            {
                decimal sold = Math.Min(q, quantity);
                cost -= cost / quantity * sold;
                quantity -= sold;
            }
        }

        return quantity > 0 ? decimal.Round(cost / quantity, 4, MidpointRounding.ToEven) : null;
    }

    /// <summary>A movement kind in Portuguese, for the screen and the assistant.</summary>
    public static string Label(InvestmentMoveKind kind) => kind switch
    {
        InvestmentMoveKind.Buy => "Compra",
        InvestmentMoveKind.Sell => "Venda",
        InvestmentMoveKind.Income => "Rendimento",
        InvestmentMoveKind.Amortization => "Amortização",
        InvestmentMoveKind.Tax => "Imposto",
        InvestmentMoveKind.Transfer => "Transferência",
        _ => "Outro",
    };
}
