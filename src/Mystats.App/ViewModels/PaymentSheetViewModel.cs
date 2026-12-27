using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mystats.App.Formatting;
using Mystats.App.Infrastructure;
using Mystats.Core.Collection;
using Mystats.Core.Overview;
using Mystats.Core.Payments;

namespace Mystats.App.ViewModels;

/// <summary>Which part of a payment is on screen.</summary>
public enum PaymentStep
{
    /// <summary>Asking for the code of the bill.</summary>
    Code,

    /// <summary>Showing who receives and how much, for the owner to confirm.</summary>
    Review,

    /// <summary>Showing where a payment that was sent stands.</summary>
    Status,
}

/// <summary>
/// The sheet of the wallet that pays a bill with real money: the code, then who receives and how much, then the owner's
/// confirmation. Money moves in <see cref="ConfirmCommand"/> only, and only with the amount in sight.
/// </summary>
public sealed partial class PaymentSheetViewModel : ObservableObject
{
    /// <summary>How long to wait before each look at a payment just sent.</summary>
    internal static readonly TimeSpan[] LookAfter = [.. new[] { 2, 3, 5, 8, 13, 21 }.Select(s => TimeSpan.FromSeconds(s))];

    private readonly BillPaymentService _payments;
    private readonly DisplayState _display;
    private readonly TimeProvider _time;
    private WalletCard? _card;
    private PaymentQuote? _quote;
    private BillPayment? _payment;
    private decimal? _balance;
    private string _problem = string.Empty;
    private bool _wasNotFound;

    /// <summary>Creates a closed sheet.</summary>
    public PaymentSheetViewModel(BillPaymentService payments, DisplayState display, TimeProvider time)
    {
        _payments = payments;
        _display = display;
        _time = time;
    }

    /// <summary>Raised when a payment was sent or its state was read.</summary>
    public event EventHandler<BillPayment>? Updated;

    /// <summary>Whether the sheet is up.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>Which part is on screen.</summary>
    [ObservableProperty]
    private PaymentStep _step;

    /// <summary>Whether the provider is being asked something, so nothing else can be done.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCodeCommand), nameof(ConfirmCommand), nameof(LookCommand), nameof(ReleaseCommand), nameof(CloseCommand), nameof(ChangeCodeCommand))]
    private bool _isBusy;

    /// <summary>The bank and the card.</summary>
    [ObservableProperty]
    private string _title = string.Empty;

    /// <summary>The bill: its total (masked when values are hidden) and when it is due.</summary>
    [ObservableProperty]
    private string _bill = string.Empty;

    /// <summary>The code being typed. It is forgotten when the sheet closes.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadCodeCommand))]
    private string _code = string.Empty;

    /// <summary>What the button that reads the code says.</summary>
    [ObservableProperty]
    private string _readText = string.Empty;

    /// <summary>What went wrong, or an empty text. It can quote the provider; its numbers are masked when values are hidden.</summary>
    [ObservableProperty]
    private string _message = string.Empty;

    /// <summary>Who receives.</summary>
    [ObservableProperty]
    private string _receiver = string.Empty;

    /// <summary>The receiver's document and bank.</summary>
    [ObservableProperty]
    private string _receiverDetail = string.Empty;

    /// <summary>What will be paid (masked when values are hidden).</summary>
    [ObservableProperty]
    private string _amount = string.Empty;

    /// <summary>What the provider charges for it.</summary>
    [ObservableProperty]
    private string _fee = string.Empty;

    /// <summary>What is left in the paying account afterwards (masked when values are hidden).</summary>
    [ObservableProperty]
    private string _balanceAfter = string.Empty;

    /// <summary>What to look at before confirming, or an empty text.</summary>
    [ObservableProperty]
    private string _warning = string.Empty;

    /// <summary>What the button that pays says.</summary>
    [ObservableProperty]
    private string _confirmText = string.Empty;

    /// <summary>Where the payment stands.</summary>
    [ObservableProperty]
    private string _statusTitle = string.Empty;

    /// <summary>What that means and what to do.</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>What the button under the state says.</summary>
    [ObservableProperty]
    private string _lookText = string.Empty;

    /// <summary>Whether the owner can say that a payment without an answer was not made.</summary>
    [ObservableProperty]
    private bool _canRelease;

    /// <summary>The last follow-up of a payment, for the tests.</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    /// <summary>Opens the sheet on a bill: on the state of its payment or, without one that counts, on the code.</summary>
    internal void Open(WalletCard card, BillPayment? payment)
    {
        ArgumentNullException.ThrowIfNull(card);
        Forget();
        _card = card;
        _payment = payment is { AllowsAnother: false } ? payment : null;
        Step = _payment is null ? PaymentStep.Code : PaymentStep.Status;
        IsOpen = true;
        Paint();
    }

    /// <summary>Closes the sheet, unless something is being asked of the provider.</summary>
    [RelayCommand(CanExecute = nameof(IsFree))]
    private void Close()
    {
        if (!IsBusy)
        {
            Dismiss();
        }
    }

    /// <summary>Closes the sheet because the bill was paid, also while the answer that says so is still being shown.</summary>
    internal void Dismiss()
    {
        IsOpen = false;
        Forget();
    }

    /// <summary>Goes back to the code.</summary>
    [RelayCommand(CanExecute = nameof(IsFree))]
    private void ChangeCode()
    {
        _quote = null;
        _problem = string.Empty;
        Step = PaymentStep.Code;
        Paint();
    }

    /// <summary>Asks the provider about the code. Moves nothing.</summary>
    [RelayCommand(CanExecute = nameof(CanReadCode))]
    private async Task ReadCodeAsync()
    {
        if (PaymentCodes.Read(Code, out string problem) is not { } code)
        {
            _problem = problem;
            Paint();
            return;
        }

        WalletCard? card = _card;
        await AskAsync(async () =>
        {
            PaymentQuote quote = await _payments.QuoteAsync(code);
            if (quote.Problem is { } refusal)
            {
                throw new PaymentException(refusal);
            }

            decimal? balance = await BalanceAsync();
            if (_card != card)
            {
                // The sheet was closed meanwhile, or is on another bill: this answer is not about it.
                return;
            }

            _balance = balance;
            _quote = quote;
            Step = PaymentStep.Review;
        });
    }

    /// <summary>Pays. This is where money leaves.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        if (_card is not { } card || _quote is not { } quote || !CanConfirm())
        {
            return;
        }

        decimal amount = AmountOf(quote, card);
        BillPayment? sent = null;
        await AskAsync(async () => sent = await _payments.PayAsync(card.AccountId, card.DueDate!, quote, amount));
        if (sent is null)
        {
            // Refused, and the bill can be paid again. The balance or the code may be what has to change.
            return;
        }

        if (_card == card)
        {
            Code = string.Empty;
            _quote = null;
            _payment = sent;
            Step = PaymentStep.Status;
            Paint();
        }

        Updated?.Invoke(this, sent);
        Following = FollowAsync(sent);
    }

    /// <summary>Looks at the payment again, or starts another one when this one took no money.</summary>
    [RelayCommand(CanExecute = nameof(IsFree))]
    private async Task LookAsync()
    {
        if (_payment is not { } payment)
        {
            return;
        }

        if (payment.AllowsAnother)
        {
            _payment = null;
            ChangeCode();
            return;
        }

        await AskAsync(async () => Take(await _payments.CheckAsync(payment)));
    }

    /// <summary>Lets the bill be paid again, on the owner's word that the payment without an answer was not made.</summary>
    [RelayCommand(CanExecute = nameof(IsFree))]
    private async Task ReleaseAsync()
    {
        if (_payment is { } payment && CanRelease)
        {
            await AskAsync(async () => Take(await _payments.ReleaseAsync(payment)));
        }
    }

    /// <summary>Writes every text again: values may have been hidden or shown.</summary>
    internal void Paint()
    {
        Message = Masked(_problem);
        ReadText = IsBusy ? "Conferindo…" : "Conferir código";
        if (_card is { } card)
        {
            Title = $"{card.Bank} {card.Subtitle}".Trim();
            Bill = "Fatura de " + _display.Money(card.Total) + (card.DueDate is { } due ? ", vence " + WalletViewModel.Short(due) : string.Empty);
            if (_quote is { } quote)
            {
                PaintReview(card, quote);
            }
        }

        if (_payment is { } payment)
        {
            PaintStatus(payment);
        }

        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private void PaintReview(WalletCard card, PaymentQuote quote)
    {
        decimal amount = AmountOf(quote, card);
        decimal cost = amount + (quote.Fee ?? 0m);
        Receiver = quote.Receiver ?? "Recebedor não informado";
        ReceiverDetail = string.Join(" · ", new[] { quote.ReceiverDocument, quote.ReceiverBank }.Where(t => t is not null));
        Amount = _display.Money(amount);
        Fee = quote.Fee switch
        {
            null => "a do seu plano no Asaas",
            0 => "sem tarifa",
            { } fee => _display.Money(fee),
        };
        BalanceAfter = _balance is not { } balance ? PtBr.Missing : balance < cost ? "saldo insuficiente" : _display.Money(balance - cost);

        var warnings = new List<string>();
        if (_balance < cost)
        {
            warnings.Add($"Faltam {_display.Money(cost - _balance.Value)} no saldo do Asaas.");
        }

        if (quote.Receiver is null)
        {
            warnings.Add("O Asaas não disse quem recebe.");
        }

        if (quote.Amount is null)
        {
            warnings.Add("O código não traz o valor: vai o da fatura.");
        }
        else if (amount != card.Total)
        {
            warnings.Add($"O código cobra {_display.Money(amount)}, e a fatura está em {_display.Money(card.Total)}.");
        }

        if (quote.AlreadyPaid is { } paid)
        {
            warnings.Add($"Já consta um pagamento de {_display.Money(paid)} neste boleto.");
        }

        if (quote.StartsOn is { } day)
        {
            warnings.Add($"O pagamento só sai em {WalletViewModel.Short(day)}.");
        }

        Warning = string.Join(Environment.NewLine, warnings);
        ConfirmText = IsBusy ? "Enviando…" : _display.HideValues ? "Mostre os valores para pagar" : "Pagar " + _display.Money(amount) + " agora";
    }

    private void PaintStatus(BillPayment payment)
    {
        CanRelease = _wasNotFound && payment is { State: PaymentState.Unknown, ProviderId: null };
        (StatusTitle, StatusText) = payment.State switch
        {
            PaymentState.Paid => ("Fatura paga", "O Asaas confirmou o pagamento de " + _display.Money(payment.Amount) + ". O banco do cartão pode levar alguns dias úteis para dar baixa."),
            PaymentState.NeedsApproval => ("Falta você autorizar", "O Asaas pede a sua autorização. Abra o app ou o site do Asaas, autorize e volte aqui."),
            PaymentState.Unknown when CanRelease => ("Pagamento não encontrado",
                "O Asaas não mostra este pagamento. Olhe o extrato no app do Asaas: se ele não estiver lá, libere a fatura para tentar de novo."),
            PaymentState.Unknown => ("Sem resposta do Asaas", "O pagamento pode ter saído. Não pague de novo, aqui ou no banco, antes de conferir."),
            PaymentState.Refunded => ("Pagamento estornado", "O dinheiro voltou para o saldo do Asaas. A fatura continua em aberto."),
            PaymentState.Failed or PaymentState.Cancelled => ("Pagamento não feito", "Nada saiu do saldo do Asaas. Você pode tentar de novo."),
            _ => ("Pagamento enviado", payment.Method == PaymentMethod.Pix
                ? "O Asaas está concluindo o Pix. Costuma levar segundos."
                : "O banco ainda vai processar o boleto. Em dia útil costuma sair no mesmo dia."),
        };
        LookText = IsBusy ? "Conferindo…" : payment.AllowsAnother ? "Tentar de novo" : "Conferir agora";
    }

    // One question to the provider at a time, with its problem on screen.
    private async Task AskAsync(Func<Task> question)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        _problem = string.Empty;
        Paint();
        try
        {
            await question();
        }
        catch (PaymentException ex)
        {
            _problem = ex.Message;
        }
        catch (Exception ex) when (DatabaseFailure.IsUnreachable(ex))
        {
            _problem = "O banco de dados não respondeu. Sem anotar o pagamento, nada é enviado.";
        }
        finally
        {
            IsBusy = false;
            Paint();
        }
    }

    // A payment just sent is looked at a few times, also with the sheet closed.
    private async Task FollowAsync(BillPayment payment)
    {
        foreach (TimeSpan wait in LookAfter)
        {
            if (!payment.IsPending || payment.ProviderId is null)
            {
                return;
            }

            await Task.Delay(wait, _time);
            try
            {
                BillPayment seen = await _payments.CheckAsync(payment);
                if (seen.State != payment.State)
                {
                    Show(seen);
                }

                payment = seen;
            }
            catch (PaymentException)
            {
                // The next look may work; the button is there after the last one.
            }
        }
    }

    private void Take(BillPayment payment)
    {
        _wasNotFound = payment is { State: PaymentState.Unknown, ProviderId: null };
        Show(payment);
    }

    private void Show(BillPayment payment)
    {
        if (_payment?.Reference == payment.Reference)
        {
            _payment = payment;
            Paint();
        }

        Updated?.Invoke(this, payment);
    }

    private async Task<decimal?> BalanceAsync()
    {
        try
        {
            return await _payments.BalanceAsync();
        }
        catch (PaymentException)
        {
            // Not worth stopping for: the provider refuses a payment without funds.
            return null;
        }
    }

    private void Forget()
    {
        _card = null;
        _quote = null;
        _payment = null;
        _balance = null;
        _wasNotFound = false;
        _problem = string.Empty;
        Code = string.Empty;
    }

    private static decimal AmountOf(PaymentQuote quote, WalletCard card) => quote.Amount ?? card.Total;

    private string Masked(string text) => _display.HideValues ? Numbers().Replace(text, PtBr.Mask) : text;

    private bool IsFree() => !IsBusy;

    private bool CanReadCode() => !IsBusy && !string.IsNullOrWhiteSpace(Code);

    // Nobody confirms an amount that is hidden.
    private bool CanConfirm() => !IsBusy && !_display.HideValues && _card is { } card && _quote is { } quote
        && !(_balance < AmountOf(quote, card) + (quote.Fee ?? 0m));

    [GeneratedRegex(@"\d+([.,]\d+)+")]
    private static partial Regex Numbers();
}
