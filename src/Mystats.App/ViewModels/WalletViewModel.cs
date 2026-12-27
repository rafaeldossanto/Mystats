using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mystats.App.Formatting;
using Mystats.Core.Collection;
using Mystats.Core.Overview;

namespace Mystats.App.ViewModels;

/// <summary>What the wallet is doing.</summary>
public enum WalletMode
{
    /// <summary>Closed, with the list of bills under it.</summary>
    Closed,

    /// <summary>Open, with every card fanned out.</summary>
    Fan,

    /// <summary>Open, with one card pulled out and ready to be paid.</summary>
    Focus,
}

/// <summary>What the mark of a card says.</summary>
public enum WalletTag
{
    /// <summary>A due date some days away, or no bill.</summary>
    Plain,

    /// <summary>Due within three days, or late.</summary>
    Soon,

    /// <summary>Paid in the simulation.</summary>
    Paid,
}

/// <summary>A card in the wallet: where it is and what it says.</summary>
public sealed partial class WalletCardItem : ObservableObject
{
    /// <summary>Creates the card.</summary>
    public WalletCardItem(WalletCard card, int position)
    {
        ArgumentNullException.ThrowIfNull(card);
        Id = card.AccountId;
        Bank = card.Bank;
        Subtitle = card.Subtitle;
        Symbol = position % 4;
        Look = BankLook.For(card.Bank);
    }

    /// <summary>The card's account id.</summary>
    public string Id { get; }

    /// <summary>The bank's name.</summary>
    public string Bank { get; }

    /// <summary>What the card is called besides the bank.</summary>
    public string Subtitle { get; }

    /// <summary>Which of the four symbols the card has, by its place among the owner's.</summary>
    public int Symbol { get; }

    /// <summary>The colors.</summary>
    public BankLook Look { get; }

    /// <summary>What the mark at the top right says.</summary>
    [ObservableProperty]
    private string _tagText = string.Empty;

    /// <summary>How the mark is colored.</summary>
    [ObservableProperty]
    private WalletTag _tag;

    /// <summary>The two lines at the bottom.</summary>
    [ObservableProperty]
    private string _detail = string.Empty;

    /// <summary>The bill's total (masked when values are hidden).</summary>
    [ObservableProperty]
    private string _amountText = string.Empty;

    /// <summary>Whether this is the card pulled out.</summary>
    [ObservableProperty]
    private bool _isOn;

    /// <summary>Whether the bill was paid in the simulation.</summary>
    [ObservableProperty]
    private bool _isPaid;

    /// <summary>Whether the card shows what is written on it: not while it is tucked in the wallet.</summary>
    [ObservableProperty]
    private bool _isReadable;

    /// <summary>Whether the keyboard and the mouse reach the card.</summary>
    [ObservableProperty]
    private bool _isReachable;

    /// <summary>Distance from the top of the stage.</summary>
    [ObservableProperty]
    private double _y;

    /// <summary>The size of the card: 1 is the whole of it.</summary>
    [ObservableProperty]
    private double _scale = 1;

    /// <summary>Which card covers which: the higher one is in front.</summary>
    [ObservableProperty]
    private int _depth;

    /// <summary>What a screen reader says.</summary>
    [ObservableProperty]
    private string _spokenName = string.Empty;
}

/// <summary>A line of the list of bills.</summary>
/// <param name="Id">The card's account id.</param>
/// <param name="Title">Bank and card.</param>
/// <param name="Detail">When it is due, and whether the value is an estimate.</param>
/// <param name="AmountText">The total (masked when values are hidden), or "Pago".</param>
/// <param name="IsPaid">Whether it was paid in the simulation.</param>
/// <param name="Look">The colors of the mark.</param>
public sealed record WalletBillRow(string Id, string Title, string Detail, string AmountText, bool IsPaid, BankLook Look);

/// <summary>A bank and the money in it.</summary>
/// <param name="Bank">The bank.</param>
/// <param name="AmountText">The balance (masked when values are hidden).</param>
public sealed record WalletBalanceRow(string Bank, string AmountText)
{
    /// <summary>The bank and the balance in one line, for the choice of who pays.</summary>
    public string Text => $"{Bank} · {AmountText}";
}

/// <summary>
/// The wallet of the Finance page: the credit cards and their bills in a wallet that opens. Paying is a <b>simulation</b>: it
/// lives in this object only, is forgotten when the bills change or the app closes, and no money moves.
/// </summary>
public sealed partial class WalletViewModel : ObservableObject
{
    /// <summary>How long the simulated payment takes.</summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(650);

    /// <summary>How long a card just paid stays in front before it goes back.</summary>
    public static readonly TimeSpan RestTime = TimeSpan.FromMilliseconds(1700);

    private const int SoonDays = 3;
    private const decimal TestStep = 500m;

    private readonly DisplayState _display;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Payment> _paid = new(StringComparer.Ordinal);
    private IReadOnlyList<WalletCard> _cards = [];
    private IReadOnlyList<WalletAccount> _accounts = [];
    private IReadOnlyList<WalletCard> _order = [];
    private FinanceOverview? _waiting;
    private DateTimeOffset? _readAt;
    private WalletAccount? _test;
    private string? _source;
    private string? _selected;
    private bool _keepsOrder;
    private bool _painting;
    private int _step;

    /// <summary>Creates an empty wallet.</summary>
    public WalletViewModel(DisplayState display, TimeProvider time)
    {
        _display = display;
        _time = time;
    }

    /// <summary>Raised when a bill was paid in the simulation, for the confetti.</summary>
    public event EventHandler? Paid;

    /// <summary>The cards, in the order the bank data brings them (<see cref="WalletCardItem.Depth"/> says which is in front).</summary>
    [ObservableProperty]
    private IReadOnlyList<WalletCardItem> _items = [];

    /// <summary>Whether there is any card.</summary>
    [ObservableProperty]
    private bool _hasCards;

    /// <summary>What the wallet is doing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClosed), nameof(IsFocused), nameof(WalletY), nameof(WalletScale), nameof(DrawerY), nameof(WalletAction))]
    private WalletMode _mode;

    /// <summary>The month of the first bill.</summary>
    [ObservableProperty]
    private string _monthText = string.Empty;

    /// <summary>What the big number is.</summary>
    [ObservableProperty]
    private string _balanceLabel = string.Empty;

    /// <summary>The money in the accounts (masked when values are hidden).</summary>
    [ObservableProperty]
    private string _balanceText = PtBr.Missing;

    /// <summary>The line under the big number, up to the amount.</summary>
    [ObservableProperty]
    private string _dueLead = string.Empty;

    /// <summary>What is left to pay (masked when values are hidden), or an empty text.</summary>
    [ObservableProperty]
    private string _dueAmount = string.Empty;

    /// <summary>The rest of the line.</summary>
    [ObservableProperty]
    private string _dueTail = string.Empty;

    /// <summary>The list of bills, in the order of the wallet.</summary>
    [ObservableProperty]
    private IReadOnlyList<WalletBillRow> _bills = [];

    /// <summary>The balance of each bank: the list, and the choice of who pays.</summary>
    [ObservableProperty]
    private IReadOnlyList<WalletBalanceRow> _balances = [];

    /// <summary>The bank that pays.</summary>
    [ObservableProperty]
    private WalletBalanceRow? _payer;

    /// <summary>When the data was read.</summary>
    [ObservableProperty]
    private string _readAtText = string.Empty;

    /// <summary>What the button under the card says.</summary>
    [ObservableProperty]
    private string _payText = string.Empty;

    /// <summary>Whether the card pulled out has a bill, so there is a button.</summary>
    [ObservableProperty]
    private bool _showsPay;

    /// <summary>Whether to ask which bank pays.</summary>
    [ObservableProperty]
    private bool _showsPayer;

    /// <summary>What to say under a card with no bill, or an empty text.</summary>
    [ObservableProperty]
    private string _info = string.Empty;

    /// <summary>Whether a made-up balance is added to the account that pays.</summary>
    [ObservableProperty]
    private bool _isTestBalance;

    /// <summary>Whether a simulated payment is running.</summary>
    [ObservableProperty]
    private bool _isPaying;

    /// <summary>Whether the wallet is closed, with the list open.</summary>
    public bool IsClosed => Mode == WalletMode.Closed;

    /// <summary>Whether a card is pulled out.</summary>
    public bool IsFocused => Mode == WalletMode.Focus;

    /// <summary>Distance of the wallet from the top of the stage.</summary>
    public double WalletY => IsClosed ? 12 : 300;

    /// <summary>The size of the wallet.</summary>
    public double WalletScale => IsClosed ? 0.93 : 1;

    /// <summary>How far down the list of bills is.</summary>
    public double DrawerY => IsClosed ? 0 : 278;

    /// <summary>What a click on the wallet does.</summary>
    public string WalletAction => Mode switch
    {
        WalletMode.Closed => "Abrir carteira",
        WalletMode.Fan => "Fechar carteira",
        _ => "Guardar cartão",
    };

    /// <summary>The return of the last paid card to the wallet, for the tests.</summary>
    internal Task Resting { get; private set; } = Task.CompletedTask;

    /// <summary>Takes a new reading. The simulated payments are forgotten when a bill changed.</summary>
    public void Show(FinanceOverview overview)
    {
        ArgumentNullException.ThrowIfNull(overview);
        if (IsPaying)
        {
            // The values may have just been hidden, which cannot wait.
            _waiting = overview;
            Paint();
            return;
        }

        _waiting = null;
        IReadOnlyList<WalletCard> cards = WalletRules.Cards(overview);
        _accounts = WalletRules.Accounts(overview);
        _readAt = overview.LastSuccessAt;
        if (_accounts.All(a => a.Bank != _source))
        {
            _source = _accounts.Count > 0 ? _accounts[0].Bank : null;
        }

        bool changed = !cards.Select(Bill).SequenceEqual(_cards.Select(Bill));
        _cards = cards;
        if (changed)
        {
            _paid.Clear();
            _keepsOrder = false;
            _selected = null;
            _step++;
            Items = cards.Select((card, i) => new WalletCardItem(card, i)).ToList();
            HasCards = cards.Count > 0;
            Mode = !HasCards ? WalletMode.Closed : Mode == WalletMode.Focus ? WalletMode.Fan : Mode;
        }

        Paint();
    }

    /// <summary>
    /// Where a card is on the stage: inside the closed wallet, fanned out, pulled out, or tucked in while another one is out.
    /// </summary>
    internal static (double Y, double Scale) Place(WalletMode mode, int index, int count, bool isOn) => mode switch
    {
        WalletMode.Closed => (25 - (Math.Min(index, 5) * 3), 0.88),
        WalletMode.Fan => (208 - (index * Math.Min(47, 150.0 / Math.Max(1, count - 1))), 0.95 - (Math.Min(index, 6) * 0.022)),
        _ when isOn => (22, 1),
        _ => (313 - (Math.Min(index, 4) * 3), 0.94),
    };

    /// <summary>Opens the wallet, closes it, or puts the card back in it.</summary>
    [RelayCommand]
    private void TapWallet() => Go(Mode == WalletMode.Fan ? WalletMode.Closed : WalletMode.Fan);

    /// <summary>Raises or lowers the list of bills.</summary>
    [RelayCommand]
    private void ToggleList() => Go(IsClosed ? WalletMode.Fan : WalletMode.Closed);

    /// <summary>Pulls a card out, or puts it back.</summary>
    [RelayCommand]
    private void TapCard(string id)
    {
        if (IsFocused && _selected == id)
        {
            Go(WalletMode.Fan);
        }
        else
        {
            Go(WalletMode.Focus, id);
        }
    }

    /// <summary>One step back (the Esc key).</summary>
    [RelayCommand]
    private void Back() => Go(IsFocused ? WalletMode.Fan : WalletMode.Closed);

    /// <summary>Pays the bill of the card pulled out, in the simulation, or takes the payment back.</summary>
    [RelayCommand(CanExecute = nameof(CanPay))]
    private async Task PayAsync()
    {
        if (Selected is not { HasBill: true } card || IsPaying)
        {
            return;
        }

        if (_paid.Remove(card.AccountId))
        {
            _step++;
            Paint();
            return;
        }

        if (_source is not { } source || Funds(source) < card.Total)
        {
            return;
        }

        IsPaying = true;
        Paint();
        await Task.Delay(SettleTime, _time);
        IsPaying = false;

        // The card stays where it is while it is stamped, and only then goes to the end of the line.
        _keepsOrder = true;
        _paid[card.AccountId] = new Payment(source, card.Total, _time.GetUtcNow());
        Paint();
        Paid?.Invoke(this, EventArgs.Empty);
        Resting = PutBackAsync(card.AccountId, ++_step);
    }

    private bool CanPay() => !IsPaying && Selected is { HasBill: true } card
        && (_paid.ContainsKey(card.AccountId) || (_source is { } source && Funds(source) >= card.Total));

    /// <summary>Adds a made-up balance big enough for every bill, or takes it away. Either way the simulation starts over.</summary>
    [RelayCommand]
    private void ToggleTestBalance()
    {
        if (!HasCards || IsPaying || (_test is null && _source is null))
        {
            return;
        }

        _paid.Clear();
        _keepsOrder = false;
        _step++;
        _test = _test is null
            ? new WalletAccount(_source!, (Math.Ceiling(_cards.Sum(c => c.Total) / TestStep) * TestStep) + TestStep)
            : null;
        Paint();
    }

    partial void OnPayerChanged(WalletBalanceRow? value)
    {
        if (!_painting && value is not null && value.Bank != _source)
        {
            _source = value.Bank;
            Paint();
        }
    }

    private WalletCard? Selected => _cards.FirstOrDefault(c => c.AccountId == _selected);

    private static (string, decimal, string?) Bill(WalletCard card) => (card.AccountId, card.Total, card.DueDate);

    private async Task PutBackAsync(string id, int step)
    {
        await Task.Delay(RestTime, _time);
        if (_waiting is { } overview)
        {
            Show(overview);
        }

        if (step == _step && _selected == id)
        {
            Go(WalletMode.Fan);
        }
    }

    private void Go(WalletMode mode, string? id = null)
    {
        if (!HasCards || IsPaying)
        {
            return;
        }

        _step++;
        _keepsOrder = false;
        _selected = id;
        Mode = mode;
        Paint();
    }

    /// <summary>The money of a bank now: what was read, the made-up balance and what the simulation already took.</summary>
    private decimal Funds(string bank) =>
        _accounts.Where(a => a.Bank == bank).Sum(a => a.Balance)
        + (_test?.Bank == bank ? _test.Balance : 0m)
        - _paid.Values.Where(p => p.Bank == bank).Sum(p => p.Amount);

    private void Paint()
    {
        _painting = true;
        try
        {
            if (!_keepsOrder || _order.Count != _cards.Count)
            {
                _order = WalletRules.Order(_cards, _paid.ToDictionary(p => p.Key, p => p.Value.At, StringComparer.Ordinal));
            }

            PaintCards();
            PaintTotals();
            PaintActions();
            PaintList();
        }
        finally
        {
            _painting = false;
        }

        PayCommand.NotifyCanExecuteChanged();
    }

    private void PaintCards()
    {
        Dictionary<string, WalletCardItem> items = Items.ToDictionary(i => i.Id, StringComparer.Ordinal);
        for (int i = 0; i < _order.Count; i++)
        {
            WalletCard card = _order[i];
            WalletCardItem item = items[card.AccountId];
            bool on = IsFocused && _selected == card.AccountId;
            Payment? payment = _paid.GetValueOrDefault(card.AccountId);
            (double y, double scale) = Place(Mode, i, _order.Count, on);

            item.Y = y;
            item.Scale = scale;
            item.Depth = 40 - i;
            item.IsOn = on;
            item.IsPaid = payment is not null;
            item.IsReadable = Mode == WalletMode.Fan || on;
            item.IsReachable = Mode == WalletMode.Fan || on;
            item.Tag = payment is not null ? WalletTag.Paid : card.DueDate is { } due && DaysTo(due) <= SoonDays ? WalletTag.Soon : WalletTag.Plain;
            item.TagText = payment is not null ? "Pago" : card.DueDate is null ? "Sem fatura" : DueText(card.DueDate);
            item.AmountText = card.HasBill ? _display.Money(card.Total) : "Zerada";
            item.Detail = payment is not null
                ? "Pago na simulação" + Environment.NewLine + "com " + payment.Bank
                : card.DueDate is { } day
                    ? "Vence " + Short(day) + Environment.NewLine + (card.IsEstimate ? "Valor estimado" : "Fatura fechada")
                    : "Nenhuma fatura aberta";
            item.SpokenName = $"{card.Bank} {card.Subtitle}, " + (card.HasBill ? $"{item.AmountText}, {item.TagText}" : "sem fatura");
        }
    }

    private void PaintTotals()
    {
        List<WalletCard> open = _cards.Where(c => c.HasBill && !_paid.ContainsKey(c.AccountId)).ToList();
        BalanceText = _display.Money(_accounts.Sum(a => Funds(a.Bank)));
        BalanceLabel = _test is null ? "Saldo nas contas" : "Saldo de teste nas contas";
        IsTestBalance = _test is not null;
        DueLead = open.Count > 0 ? "Falta pagar " : _paid.Count > 0 ? "Tudo pago neste mês" : "Nenhuma fatura para pagar";
        DueAmount = open.Count > 0 ? _display.Money(open.Sum(c => c.Total)) : string.Empty;
        DueTail = open.Count > 0 ? $" em {open.Count} {(open.Count == 1 ? "fatura" : "faturas")}" : string.Empty;

        string? first = _cards.Where(c => c.HasBill).Select(c => c.DueDate).Min(StringComparer.Ordinal);
        DateOnly month = DayKey.Parse(first ?? DayKey.Today(_time));
        string name = Month(month);
        MonthText = $"{char.ToUpper(name[0], PtBr.Culture)}{name[1..]} {month.Year}";
    }

    private void PaintActions()
    {
        WalletCard? card = IsFocused ? Selected : null;
        if (card is null)
        {
            // What was there stays while it fades out.
            return;
        }

        bool paid = _paid.ContainsKey(card.AccountId);
        decimal missing = card.Total - (_source is null ? 0m : Funds(_source));
        ShowsPay = card.HasBill;
        ShowsPayer = card.HasBill && !paid && _accounts.Count > 0;
        Info = card.HasBill ? string.Empty
            : card.AvailableCredit is { } free ? "Limite livre: " + _display.Money(free)
            : "Nada para pagar";
        PayText = paid ? "Desfazer"
            : IsPaying ? "Confirmando…"
            : missing > 0 ? "Faltam " + _display.Money(missing)
            : "Pagar " + _display.Money(card.Total);
    }

    private void PaintList()
    {
        List<WalletBalanceRow> balances = _accounts.Select(a => new WalletBalanceRow(a.Bank, _display.Money(Funds(a.Bank)))).ToList();
        if (!balances.SequenceEqual(Balances))
        {
            Balances = balances;
        }

        Payer = Balances.FirstOrDefault(b => b.Bank == _source);
        Bills = _order.Select(card =>
        {
            Payment? payment = _paid.GetValueOrDefault(card.AccountId);
            string detail = payment is not null ? "Pago com " + payment.Bank
                : card.DueDate is null ? "Nenhuma fatura aberta"
                : DueText(card.DueDate) + (card.IsEstimate ? " · valor estimado"
                    : card.MinimumPayment is { } minimum and > 0 ? " · mínimo " + _display.Money(minimum)
                    : string.Empty);
            return new WalletBillRow(card.AccountId, $"{card.Bank} {card.Subtitle}".Trim(), detail,
                payment is null ? _display.Money(card.Total) : "Pago", payment is not null, BankLook.For(card.Bank));
        }).ToList();

        ReadAtText = _readAt is { } at ? "Dados de " + ReadAt(at) : string.Empty;
    }

    private string ReadAt(DateTimeOffset at)
    {
        DateTimeOffset local = TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone);
        return Short(DayKey.ToText(DateOnly.FromDateTime(local.DateTime))) + ", " + local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    private int DaysTo(string day) => DayKey.Parse(day).DayNumber - DayKey.Parse(DayKey.Today(_time)).DayNumber;

    private string DueText(string day) => DaysTo(day) switch
    {
        -1 => "Venceu há 1 dia",
        < 0 and var days => $"Venceu há {-days} dias",
        0 => "Vence hoje",
        1 => "Vence amanhã",
        <= SoonDays and var days => $"Vence em {days} dias",
        _ => "Vence " + Short(day),
    };

    private static string Short(string day)
    {
        DateOnly date = DayKey.Parse(day);
        return $"{date.Day} {Month(date)}";
    }

    // "dez", without the dot some systems put after it.
    private static string Month(DateOnly date) => date.ToString("MMM", PtBr.Culture).TrimEnd('.');

    private sealed record Payment(string Bank, decimal Amount, DateTimeOffset At);
}
