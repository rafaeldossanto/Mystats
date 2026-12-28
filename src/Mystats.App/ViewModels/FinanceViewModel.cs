using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Core.Payments;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>What was spent in a category this month, against the previous one.</summary>
/// <param name="Name">The category.</param>
/// <param name="ValueText">Spent this month (masked when values are hidden).</param>
/// <param name="PreviousText">Spent in the previous month up to the same day.</param>
/// <param name="Share">This month as a share of the largest value shown; 0 while values are hidden.</param>
/// <param name="PreviousShare">The previous month on the same scale.</param>
public sealed record CategoryRow(string Name, string ValueText, string PreviousText, double Share, double PreviousShare);

/// <summary>An upcoming bill row.</summary>
/// <param name="Title">Institution and account.</param>
/// <param name="DueText">When it is due.</param>
/// <param name="TotalText">The total (masked when values are hidden).</param>
/// <param name="MinimumText">The minimum payment, or <c>null</c>.</param>
public sealed record BillRow(string Title, string DueText, string TotalText, string? MinimumText);

/// <summary>A top expense row.</summary>
/// <param name="DateText">Day and month.</param>
/// <param name="Description">The description (masked when values are hidden).</param>
/// <param name="Category">The category, in Portuguese.</param>
/// <param name="AmountText">The amount (masked when values are hidden).</param>
public sealed record ExpenseRow(string DateText, string Description, string? Category, string AmountText);

/// <summary>An investment row.</summary>
/// <param name="Title">Name and ticker.</param>
/// <param name="Detail">Shares, price and average price (masked when values are hidden), or the kind.</param>
/// <param name="BalanceText">Current balance (masked when values are hidden).</param>
/// <param name="ResultText">Gain or loss against the invested amount, or <c>null</c> when unknown.</param>
/// <param name="ResultTone">How the result is colored.</param>
public sealed record InvestmentRow(string Title, string Detail, string BalanceText, string? ResultText, Tone ResultTone);

/// <summary>An investment movement row.</summary>
/// <param name="DateText">Day and month.</param>
/// <param name="Title">What it was and on which asset.</param>
/// <param name="Detail">Shares times price, or <c>null</c> (masked when values are hidden).</param>
/// <param name="AmountText">The amount (masked when values are hidden).</param>
public sealed record InvestmentMoveRow(string DateText, string Title, string? Detail, string AmountText);

/// <summary>The Finance area: net worth, month spending, upcoming bills and the biggest expenses.</summary>
public sealed partial class FinanceViewModel : AreaViewModel<FinanceOverview>
{
    private const int MaxCategories = 8;
    private readonly IFinanceOverviewQuery _query;

    /// <summary>Creates the area.</summary>
    public FinanceViewModel(IFinanceOverviewQuery query, PayeeRulesViewModel payeeRules, AreaContext context, BillPaymentService? payments = null)
        : base(AppPage.Finance, "Finanças", [SourceIds.Finance], context)
    {
        _query = query;
        PayeeRules = payeeRules;
        Wallet = new WalletViewModel(context.Display, context.Time, payments);
        payeeRules.Changed += (_, _) => _ = RefreshAsync();
        CardCaption = "Patrimônio";
    }

    /// <summary>Where the owner corrects a category or marks a yearly charge.</summary>
    public PayeeRulesViewModel PayeeRules { get; }

    /// <summary>The credit cards and their bills in a wallet that opens.</summary>
    public WalletViewModel Wallet { get; }

    /// <summary>Whether the page shows the wallet instead of the summary.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsWallet))]
    private bool _isWalletOpen;

    /// <summary>Whether the wallet is on screen: open, and with something read to put in it.</summary>
    public bool ShowsWallet => IsWalletOpen && HasData;

    /// <summary>Shows the summary.</summary>
    [RelayCommand]
    private void ShowSummary() => IsWalletOpen = false;

    /// <summary>Shows the wallet.</summary>
    [RelayCommand]
    private Task ShowWalletAsync()
    {
        IsWalletOpen = true;
        return Wallet.ReadPaymentsAsync();
    }

    /// <inheritdoc />
    public override string EmptyText => "Ainda não há dados de finanças. Configure a Pluggy em Configurações para começar.";

    /// <summary>Net worth.</summary>
    [ObservableProperty]
    private string _netWorthText = PtBr.Missing;

    /// <summary>Sum of the account balances.</summary>
    [ObservableProperty]
    private string _balanceText = PtBr.Missing;

    /// <summary>Total invested.</summary>
    [ObservableProperty]
    private string _investedText = PtBr.Missing;

    /// <summary>Credit card debt.</summary>
    [ObservableProperty]
    private string _cardDebtText = PtBr.Missing;

    /// <summary>The day the totals refer to.</summary>
    [ObservableProperty]
    private string _asOfText = string.Empty;

    /// <summary>Spending of the month so far.</summary>
    [ObservableProperty]
    private string _spendingText = PtBr.Missing;

    /// <summary>The same period of the previous month.</summary>
    [ObservableProperty]
    private string _spendingPreviousText = PtBr.Missing;

    /// <summary>The change against the previous month.</summary>
    [ObservableProperty]
    private string _spendingDeltaText = string.Empty;

    /// <summary>How the change is colored.</summary>
    [ObservableProperty]
    private Tone _spendingDeltaTone;

    /// <summary>Net worth over the last 90 days.</summary>
    [ObservableProperty]
    private ChartModel _netWorthChart = ChartModel.Empty;

    /// <summary>Spending by category: this month against the previous one.</summary>
    [ObservableProperty]
    private IReadOnlyList<CategoryRow> _categories = [];

    /// <summary>One total for each due month, including its estimate status.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _billTotals = [];

    /// <summary>Unpaid bills, soonest first.</summary>
    [ObservableProperty]
    private IReadOnlyList<BillRow> _upcomingBills = [];

    /// <summary>The five biggest expenses of the month.</summary>
    [ObservableProperty]
    private IReadOnlyList<ExpenseRow> _topExpenses = [];

    /// <summary>The investments held, largest first.</summary>
    [ObservableProperty]
    private IReadOnlyList<InvestmentRow> _investments = [];

    /// <summary>The latest investment movements.</summary>
    [ObservableProperty]
    private IReadOnlyList<InvestmentMoveRow> _investmentMoves = [];

    /// <summary>Whether there is any investment or movement to show.</summary>
    [ObservableProperty]
    private bool _hasInvestments;

    /// <inheritdoc />
    protected override Task<FinanceOverview> QueryAsync() => _query.GetAsync();

    /// <summary>The percent change from <paramref name="previous"/> to <paramref name="current"/>, or <c>null</c> without a base.</summary>
    public static double? Change(decimal current, decimal previous) =>
        previous == 0 ? null : (double)((current - previous) / previous * 100m);

    /// <inheritdoc />
    protected override void Project(FinanceOverview overview)
    {
        HasData = overview.AsOfDay is not null
            || overview.NetWorthSeries.Count > 0
            || overview.SpendingByCategory.Count > 0
            || overview.UpcomingBills.Count > 0
            || overview.TopExpenses.Count > 0
            || overview.Investments.Count > 0;
        OnPropertyChanged(nameof(ShowsWallet));

        NetWorthText = Display.Money(overview.NetWorth);
        BalanceText = Display.Money(overview.TotalBalance);
        InvestedText = Display.Money(overview.Invested);
        CardDebtText = Display.Money(overview.CardDebt);
        AsOfText = overview.AsOfDay is { } day ? "Posição de " + PtBr.ShortDay(day) : string.Empty;

        SpendingComparison spending = overview.MonthSpending;
        SpendingText = Display.Money(spending.Current);
        SpendingPreviousText = Display.Money(spending.Previous);
        (string deltaText, Tone deltaTone) = DescribeChange(spending);
        SpendingDeltaText = deltaText;
        SpendingDeltaTone = deltaTone;

        NetWorthChart = new ChartModel(
            overview.NetWorthSeries.Select(p => PtBr.ShortDay(p.Day)).ToList(),
            [new ChartSeries("Patrimônio", overview.NetWorthSeries.Select(p => (double?)(double)p.Value).ToList(), Palette.Finance)],
            PtBr.MoneyCompact,
            v => PtBr.Money((decimal)v),
            ZeroBased: false);

        List<CategorySpending> categories = overview.SpendingByCategory.Take(MaxCategories).ToList();
        // A bar tells how much too, so while values are hidden there is none.
        decimal most = Display.HideValues ? 0 : categories.Select(c => Math.Max(c.Current, c.Previous)).DefaultIfEmpty().Max();
        Categories = categories.Select(c => new CategoryRow(
            c.Label,
            Display.Money(c.Current),
            Display.Money(c.Previous),
            most > 0 ? (double)(c.Current / most) : 0,
            most > 0 ? (double)(c.Previous / most) : 0)).ToList();

        string today = DayKey.Today(Time);
        IReadOnlyList<BillMonth> months = overview.BillMonths;
        BillTotals = months.Select(m => $"{MonthLabel(m)} · {Display.Money(m.Total)}{EstimateLabel(m)}").ToList();
        UpcomingBills = overview.UpcomingBills.Select(b => new BillRow(
            BillTitle(b),
            BillDetail(b, today),
            Display.Money(b.Total),
            b.MinimumPayment is { } minimum ? "mínimo " + Display.Money(minimum) : null)).ToList();

        TopExpenses = overview.TopExpenses.Select(e => new ExpenseRow(
            PtBr.ShortDay(e.Date),
            Display.Sensitive(string.IsNullOrWhiteSpace(e.Merchant) ? e.Description : e.Merchant),
            e.CategoryLabel,
            Display.Money(e.Amount))).ToList();

        Investments = overview.Investments.Select(ToRow).ToList();
        InvestmentMoves = overview.InvestmentMoves.Select(ToRow).ToList();
        HasInvestments = Investments.Count > 0 || InvestmentMoves.Count > 0;
        Wallet.Show(overview);

        CardHeadline = NetWorthText;
        Figures =
        [
            new Kpi("Saldo em contas", BalanceText, string.Empty),
            new Kpi("Investido", InvestedText, string.Empty),
            new Kpi("Dívida no cartão", CardDebtText, string.Empty, overview.CardDebt > 0 ? Tone.Bad : Tone.Neutral),
        ];
        CategorySpending? topCategory = overview.SpendingByCategory.FirstOrDefault(c => c.Current > 0);
        BillMonth? next = months.FirstOrDefault();
        CardLines =
        [
            new("Saldo", BalanceText),
            new("Investido", InvestedText),
            new("Dívida no cartão", CardDebtText, overview.CardDebt > 0 ? Tone.Bad : Tone.Neutral),
            new("Gastos no mês", spending.Current == 0 && spending.Previous == 0 ? PtBr.Missing : SpendingText + (deltaText.Length > 0 ? " · " + deltaText : string.Empty), deltaTone),
            new("Maior categoria", topCategory is null ? PtBr.Missing : $"{topCategory.Label} · {Display.Money(topCategory.Current)}"),
            new(next is null ? "Próxima fatura" : "Faturas · " + MonthLabel(next),
                next is null ? PtBr.Missing : Display.Money(next.Total) + EstimateLabel(next)),
        ];

        // The strip: net worth over the last 30 days and its change (money, so nothing is drawn while values are hidden).
        List<decimal> recent = overview.NetWorthSeries.TakeLast(30).Select(p => p.Value).ToList();
        CardSpark = Display.HideValues ? [] : recent.Select(v => (double)v).ToList();
        if (recent.Count >= 2)
        {
            decimal change = recent[^1] - recent[0];
            CardTrend = (change >= 0 ? "+" : "-") + Display.Money(Math.Abs(change)) + $" ({recent.Count} d)";
            CardTrendTone = change >= 0 ? Tone.Good : Tone.Bad;
        }
        else
        {
            CardTrend = string.Empty;
            CardTrendTone = Tone.Neutral;
        }
    }

    private static (string Text, Tone Tone) DescribeChange(SpendingComparison spending)
    {
        if (spending.Current == 0 && spending.Previous == 0)
        {
            return (string.Empty, Tone.Neutral);
        }

        double? change = Change(spending.Current, spending.Previous);
        if (change is null)
        {
            return ("sem base no mês anterior", Tone.Neutral);
        }

        string text = PtBr.SignedPercent(change.Value) + " vs. mês anterior";
        double rounded = Math.Round(change.Value, MidpointRounding.AwayFromZero);
        return (text, rounded > 0 ? Tone.Warning : rounded < 0 ? Tone.Good : Tone.Neutral);
    }

    private InvestmentRow ToRow(InvestmentPosition position)
    {
        string title = position.Code is { } code && !string.Equals(code, position.Name, StringComparison.OrdinalIgnoreCase)
            ? $"{position.Name} · {code}"
            : position.Name;
        var parts = new List<string>();
        if (position.Quantity is { } quantity && quantity > 0)
        {
            string held = Shares(quantity, position.Subtype);
            parts.Add(position.UnitPrice is { } price ? $"{held} × {PtBr.Money(price)}" : held);
            if (position.AveragePrice is { } average)
            {
                parts.Add("preço médio " + PtBr.Money(average));
            }
        }

        string detail = parts.Count == 0
            ? KindLabel(position.Kind) + (position.DueDate is { } due ? " · vence " + PtBr.ShortDay(due) : string.Empty)
            : Display.Sensitive(string.Join(" · ", parts));

        decimal? cost = position.AveragePrice is { } avg && position.Quantity is { } q ? avg * q : position.InvestedAmount;
        decimal? result = position.Profit ?? (cost is { } c && c > 0 ? position.Balance - c : null);
        string? resultText = result is { } r ? (r >= 0 ? "+" : "−") + Display.Money(Math.Abs(r)) : null;
        return new InvestmentRow(title, detail, Display.Money(position.Balance), resultText,
            result is null || result == 0 ? Tone.Neutral : result > 0 ? Tone.Good : Tone.Bad);
    }

    private InvestmentMoveRow ToRow(InvestmentMove move)
    {
        string asset = move.Code ?? move.Name;
        string? detail = move.Quantity is { } q && q > 0
            ? Display.Sensitive(Shares(q, null) + (move.UnitPrice is { } price ? " × " + PtBr.Money(price) : string.Empty)
                + (move.Fees is { } fees && fees > 0 ? " · taxas " + PtBr.Money(fees) : string.Empty))
            : null;
        return new InvestmentMoveRow(PtBr.ShortDay(move.Date), $"{InvestmentRules.Label(move.Kind)} · {asset}", detail, Display.Money(move.Amount));
    }

    private static string Shares(decimal quantity, string? subtype)
    {
        bool stock = subtype is "STOCK" or "BDR";
        string number = quantity.ToString("#,##0.######", PtBr.Culture);
        return quantity == 1 ? $"{number} {(stock ? "ação" : "cota")}" : $"{number} {(stock ? "ações" : "cotas")}";
    }

    private static string KindLabel(string? kind) => kind switch
    {
        "Treasury" => "Tesouro",
        "Retirement" => "Previdência",
        "FixedIncome" => "Renda fixa",
        "Fund" => "Fundo",
        "Equity" => "Renda variável",
        _ => "Investimento",
    };

    private static string MonthLabel(BillMonth month) =>
        DayKey.Parse(month.Month + "-01").ToString("MMM/yyyy", PtBr.Culture);

    private static string EstimateLabel(BillMonth month) =>
        month.IsStale ? " · estimativa desatualizada" : month.IsEstimate ? " · estimativa" : "";

    private string BillDetail(UpcomingBill bill, string today)
    {
        if (!bill.IsEstimate)
        {
            return DescribeDue(bill.DueDate, today);
        }

        var lines = new List<string> { $"Previsão para {PtBr.ShortDay(bill.DueDate)}" };
        if (bill.Forecast is { } f)
        {
            if (f.IsStale)
            {
                lines.Add("Dados incompletos ou desatualizados");
            }

            if (f.SourceDay is not null)
            {
                lines.Add($"Dados de {PtBr.ShortDay(f.SourceDay)}");
            }

            lines.Add(f.UsesBalance ? "Pelo saldo comprometido" : "Pelos lançamentos disponíveis");
            if (f.ProjectedInstallments > 0)
            {
                lines.Add($"Parcelas previstas incluídas · {Display.Money(f.ProjectedInstallments)}");
            }

            if (f.UsesBalance && f.LaterInstallments > 0)
            {
                lines.Add($"Meses posteriores descontados · {Display.Money(f.LaterInstallments)}");
            }

            if (f.Difference != 0)
            {
                lines.Add($"Já incluído, sem detalhamento · {Display.Money(f.Difference)}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string BillTitle(UpcomingBill bill)
    {
        string?[] parts = [bill.Institution, bill.AccountName];
        string title = string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        return title.Length > 0 ? title : "Fatura";
    }

    private static string DescribeDue(string dueDay, string today)
    {
        int days = DayKey.Parse(dueDay).DayNumber - DayKey.Parse(today).DayNumber;
        string when = days switch
        {
            0 => "hoje",
            1 => "amanhã",
            < 0 => $"atrasada {-days} d",
            _ => $"em {days} dias",
        };
        return $"vence {PtBr.ShortDay(dueDay)} ({when})";
    }
}
