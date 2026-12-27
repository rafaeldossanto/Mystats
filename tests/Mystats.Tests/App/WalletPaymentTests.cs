using Mystats.App.Formatting;
using Mystats.App.ViewModels;
using Mystats.Core.Config;
using Mystats.Core.Overview;
using Mystats.Core.Payments;
using Mystats.Tests.Payments;

namespace Mystats.Tests.App;

/// <summary>The wallet with a key: it pays for real, through a fake Asaas.</summary>
public class WalletPaymentTests
{
    private readonly Harness _h = new();
    private readonly FakePayer _payer = new();
    private readonly FakePaymentStore _store = new();

    private WalletViewModel Open()
    {
        var wallet = new WalletViewModel(_h.Display, _h.Time, new BillPaymentService(_payer, _store, _h.Settings, _h.Time));
        wallet.Show(Samples.Finance());
        return wallet;
    }

    private static WalletCardItem Card(WalletViewModel wallet) => wallet.Items.Single(i => i.Id == "card-soon");

    // Pulls the card out, pastes the code and has it read.
    private static async Task<PaymentSheetViewModel> ReviewAsync(WalletViewModel wallet, string code = SampleCodes.Pix)
    {
        wallet.TapCardCommand.Execute("card-soon");
        await wallet.PayCommand.ExecuteAsync(null);
        PaymentSheetViewModel sheet = wallet.Sheet!;
        sheet.Code = code;
        await sheet.ReadCodeCommand.ExecuteAsync(null);
        return sheet;
    }

    [Fact]
    public async Task With_a_key_the_simulation_is_gone_and_the_bar_says_so()
    {
        WalletViewModel wallet = Open();
        await wallet.ReadPaymentsAsync();
        wallet.TapCardCommand.Execute("card-soon");

        Assert.Equal((true, "Paga de verdade, pelo Asaas", "Asaas · R$ 5.000,00"), (wallet.IsReal, wallet.Notice, wallet.PayerBalanceText));
        Assert.Equal((false, "Pagar R$ 412,50"), (wallet.ShowsPayer, wallet.PayText));
        wallet.ToggleTestBalanceCommand.Execute(null);
        Assert.False(wallet.IsTestBalance);

        _payer.Account = PayerAccount.Test;
        Assert.Equal("Teste do Asaas: nada é pago", wallet.Notice);
        _payer.Account = PayerAccount.None;
        Assert.Equal((true, "Simulação: nada sai da conta"), (wallet.IsSimulation, wallet.Notice));
    }

    [Fact]
    public async Task In_demonstration_mode_the_key_pays_nothing()
    {
        await _h.Settings.SaveAsync(new MystatsSettings { DemoMode = true }, TestContext.Current.CancellationToken);

        Assert.True(Open().IsSimulation);
    }

    [Fact]
    public async Task The_owner_sees_who_receives_and_confirms_before_anything_is_paid()
    {
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);

        Assert.Equal((true, PaymentStep.Review, "Nubank Platinum"), (sheet.IsOpen, sheet.Step, sheet.Title));
        Assert.Equal(("BANCO EXEMPLO S.A.", "00.000.000/0001-00 · Banco Exemplo"), (sheet.Receiver, sheet.ReceiverDetail));
        Assert.Equal(("R$ 412,50", "R$ 4.587,50", string.Empty), (sheet.Amount, sheet.BalanceAfter, sheet.Warning));
        Assert.Equal("Pagar R$ 412,50 agora", sheet.ConfirmText);
        Assert.Empty(_payer.Orders);

        sheet.CloseCommand.Execute(null);
        Assert.Equal((false, string.Empty), (sheet.IsOpen, sheet.Code));
        Assert.Empty(_payer.Orders);
        Assert.Empty(_store.Stored);
    }

    [Fact]
    public async Task A_payment_is_followed_until_it_is_paid_and_then_the_card_is_stamped()
    {
        WalletViewModel wallet = Open();
        int bursts = 0;
        wallet.Paid += (_, _) => bursts++;
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);

        await sheet.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal((PaymentStep.Status, "Pagamento enviado", string.Empty), (sheet.Step, sheet.StatusTitle, sheet.Code));
        Assert.Equal((WalletTag.Waiting, "Processando", false), (Card(wallet).Tag, Card(wallet).TagText, Card(wallet).IsPaid));
        Assert.Equal((0, "Ver pagamento"), (bursts, wallet.PayText));
        Assert.Equal("Falta pagar R$ 1.317,90 em 3 faturas", wallet.DueLead + wallet.DueAmount + wallet.DueTail);

        _h.Time.Advance(PaymentSheetViewModel.LookAfter[0]);
        await sheet.Following;

        Assert.False(sheet.IsOpen);
        Assert.Equal((WalletTag.Paid, "Pago", true), (Card(wallet).Tag, Card(wallet).TagText, Card(wallet).IsPaid));
        Assert.Equal((1, "Fatura paga", false), (bursts, wallet.PayText, wallet.PayCommand.CanExecute(null)));
        Assert.Equal("Falta pagar R$ 905,40 em 2 faturas", wallet.DueLead + wallet.DueAmount + wallet.DueTail);
        Assert.Equal("R$ 1.100,20", wallet.BalanceText);

        _h.Time.Advance(WalletViewModel.RestTime);
        await wallet.Resting;
        Assert.Equal(WalletMode.Fan, wallet.Mode);
        Assert.Equal("card-soon", wallet.Items.MinBy(i => i.Depth)!.Id);

        // Another start of the app, over the same database.
        WalletViewModel again = Open();
        await again.ReadPaymentsAsync();
        Assert.True(Card(again).IsPaid);
        Assert.Single(_payer.Orders);
    }

    [Fact]
    public async Task Without_an_answer_the_bill_is_held_until_the_owner_releases_it()
    {
        _payer.Pay = _ => throw new PaymentException("Sem resposta.", PaymentProblem.Uncertain);
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);

        await sheet.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal(("Sem resposta do Asaas", false), (sheet.StatusTitle, sheet.CanRelease));
        Assert.Equal((WalletTag.Waiting, "Conferir"), (Card(wallet).Tag, Card(wallet).TagText));

        await sheet.LookCommand.ExecuteAsync(null);
        Assert.Equal(("Pagamento não encontrado", true), (sheet.StatusTitle, sheet.CanRelease));

        await sheet.ReleaseCommand.ExecuteAsync(null);
        Assert.Equal(("Pagamento não feito", "Tentar de novo"), (sheet.StatusTitle, sheet.LookText));
        Assert.Equal(WalletTag.Soon, Card(wallet).Tag);

        await sheet.LookCommand.ExecuteAsync(null);
        Assert.Equal(PaymentStep.Code, sheet.Step);
        Assert.Single(_payer.Orders);
    }

    [Fact]
    public async Task A_payment_waiting_for_the_owner_says_where_to_authorize_it()
    {
        _payer.Pay = _ => new PaymentUpdate("pix-1", PaymentState.NeedsApproval, null, null);
        _payer.State = id => new PaymentUpdate(id, PaymentState.NeedsApproval, null, null);
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);
        await sheet.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(("Falta você autorizar", "Falta autorizar"), (sheet.StatusTitle, Card(wallet).TagText));

        sheet.CloseCommand.Execute(null);
        await wallet.PayCommand.ExecuteAsync(null);
        Assert.Equal((true, PaymentStep.Status), (sheet.IsOpen, sheet.Step));
        _payer.State = id => new PaymentUpdate(id, PaymentState.Paid, null, null);
        await sheet.LookCommand.ExecuteAsync(null);
        Assert.Equal((true, false), (Card(wallet).IsPaid, sheet.IsOpen)); // out of the way of the stamp
    }

    [Fact]
    public async Task A_refusal_stays_on_the_review_and_can_be_tried_again()
    {
        _payer.Pay = _ => throw new PaymentException("O Asaas recusou: limite de R$ 100,00.");
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);

        await sheet.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal((PaymentStep.Review, "O Asaas recusou: limite de R$ 100,00."), (sheet.Step, sheet.Message));
        Assert.True(sheet.ConfirmCommand.CanExecute(null));
        Assert.Equal(WalletTag.Soon, Card(wallet).Tag);
        _h.Display.HideValues = true;
        wallet.Show(Samples.Finance());
        Assert.Equal($"O Asaas recusou: limite de R$ {PtBr.Mask}.", sheet.Message);
    }

    [Fact]
    public async Task What_is_odd_about_the_code_is_said_before_the_button()
    {
        _payer.Balance = 100m;
        _payer.Quote = code => new PaymentQuote(code, null, null, null, 450m, 1.99m, "2026-12-03", 50m, null);
        PaymentSheetViewModel sheet = await ReviewAsync(Open(), SampleCodes.Boleto);

        Assert.Equal(
            [
                "Faltam R$ 351,99 no saldo do Asaas.",
                "O Asaas não disse quem recebe.",
                "O código cobra R$ 450,00, e a fatura está em R$ 412,50.",
                "Já consta um pagamento de R$ 50,00 neste boleto.",
                "O pagamento só sai em 3 dez.",
            ],
            sheet.Warning.Split(Environment.NewLine));
        Assert.Equal(("R$ 1,99", "saldo insuficiente"), (sheet.Fee, sheet.BalanceAfter));
        Assert.False(sheet.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_code_without_an_amount_pays_the_bill()
    {
        _payer.Quote = code => new PaymentQuote(code, "BANCO EXEMPLO S.A.", null, null, null, 0m, null, null, null);
        PaymentSheetViewModel sheet = await ReviewAsync(Open(), SampleCodes.Boleto);

        Assert.Equal(("R$ 412,50", "sem tarifa", "O código não traz o valor: vai o da fatura."), (sheet.Amount, sheet.Fee, sheet.Warning));
        await sheet.ConfirmCommand.ExecuteAsync(null);
        Assert.Equal((412.50m, true), (_payer.Orders[0].Amount, _payer.Orders[0].IsOpenAmount));
    }

    [Fact]
    public async Task A_wrong_code_is_not_even_asked()
    {
        _payer.Quote = _ => throw new InvalidOperationException("The provider was asked.");
        PaymentSheetViewModel sheet = await ReviewAsync(Open(), SampleCodes.Pix[..^1]);

        Assert.Equal(PaymentStep.Code, sheet.Step);
        Assert.Contains("incompleto", sheet.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nobody_confirms_an_amount_that_is_hidden()
    {
        _h.Display.HideValues = true;
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);

        Assert.Equal((false, "Mostre os valores para pagar"), (sheet.ConfirmCommand.CanExecute(null), sheet.ConfirmText));
        Assert.All([sheet.Bill, sheet.Amount, sheet.BalanceAfter, sheet.Warning, wallet.PayerBalanceText], t => Assert.DoesNotMatch(@"\d,\d\d", t));
        await sheet.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(_payer.Orders);

        _h.Display.HideValues = false;
        wallet.Show(Samples.Finance());
        Assert.True(sheet.ConfirmCommand.CanExecute(null));
    }

    [Fact]
    public async Task Without_the_database_the_payment_is_not_sent()
    {
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);
        _store.Down = new TimeoutException();

        await sheet.ConfirmCommand.ExecuteAsync(null);

        Assert.Equal(PaymentStep.Review, sheet.Step);
        Assert.Contains("nada é enviado", sheet.Message, StringComparison.Ordinal);
        Assert.Empty(_payer.Orders);
        await wallet.ReadPaymentsAsync();
        Assert.Contains("banco de dados", wallet.PayerProblem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_open_bill_is_not_paid_with_real_money()
    {
        WalletViewModel wallet = Open();
        wallet.TapCardCommand.Execute("card-open");

        Assert.Equal((false, "Fatura aberta: pague depois que fechar"), (wallet.ShowsPay, wallet.Info));
        Assert.False(wallet.PayCommand.CanExecute(null));
        await wallet.PayCommand.ExecuteAsync(null);
        Assert.False(wallet.Sheet!.IsOpen);

        _payer.Account = PayerAccount.None;
        Assert.Equal((true, string.Empty), (wallet.ShowsPay, wallet.Info)); // the simulation takes any bill
    }

    [Fact]
    public async Task What_was_asked_with_one_key_is_forgotten_when_the_key_changes()
    {
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = await ReviewAsync(wallet);
        Assert.True(sheet.ConfirmCommand.CanExecute(null));

        _payer.Account = PayerAccount.Test;

        Assert.Equal((false, false), (sheet.IsOpen, sheet.ConfirmCommand.CanExecute(null)));
        await sheet.ConfirmCommand.ExecuteAsync(null);
        Assert.Empty(_payer.Orders);
    }

    [Fact]
    public async Task An_answer_that_comes_after_the_sheet_closed_is_not_used()
    {
        WalletViewModel wallet = Open();
        PaymentSheetViewModel sheet = wallet.Sheet!;
        _payer.Quote = code =>
        {
            _payer.Account = PayerAccount.Test; // the key changes while the answer is on its way
            return new PaymentQuote(code, "BANCO EXEMPLO S.A.", null, null, 412.50m, null, null, null, null);
        };
        await ReviewAsync(wallet);

        await wallet.PayCommand.ExecuteAsync(null);

        Assert.Equal((true, PaymentStep.Code, false), (sheet.IsOpen, sheet.Step, sheet.ConfirmCommand.CanExecute(null)));
    }

    [Fact]
    public async Task Esc_closes_the_sheet_before_the_card()
    {
        WalletViewModel wallet = Open();
        await ReviewAsync(wallet);

        wallet.BackCommand.Execute(null);
        Assert.Equal((false, true), (wallet.Sheet!.IsOpen, wallet.IsFocused));
        wallet.BackCommand.Execute(null);
        Assert.False(wallet.IsFocused);
    }

    [Fact]
    public async Task The_page_reads_the_payments_when_the_wallet_opens()
    {
        var finance = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.Finance()), new PayeeRulesViewModel(new FakePayeeRuleEditor()), _h.Context,
            new BillPaymentService(_payer, _store, _h.Settings, _h.Time));
        await finance.RefreshAsync();
        Assert.Equal("Asaas · " + PtBr.Missing, finance.Wallet.PayerBalanceText);

        await finance.ShowWalletCommand.ExecuteAsync(null);

        Assert.Equal("Asaas · R$ 5.000,00", finance.Wallet.PayerBalanceText);
    }
}
