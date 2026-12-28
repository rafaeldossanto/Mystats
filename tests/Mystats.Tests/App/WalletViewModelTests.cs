using Mystats.App.Controls;
using Mystats.App.Formatting;
using Mystats.App.ViewModels;
using Mystats.Core.Overview;

namespace Mystats.Tests.App;

public class WalletViewModelTests
{
    private static WalletViewModel Open(Harness h, FinanceOverview? overview = null)
    {
        var wallet = new WalletViewModel(h.Display, h.Time);
        wallet.Show(overview ?? Samples.Finance());
        return wallet;
    }

    private static WalletCardItem Card(WalletViewModel wallet, string id) => wallet.Items.Single(i => i.Id == id);

    private static async Task PayAsync(Harness h, WalletViewModel wallet)
    {
        Task paying = wallet.PayCommand.ExecuteAsync(null);
        h.Time.Advance(WalletViewModel.SettleTime);
        await paying;
    }

    [Fact]
    public void It_starts_closed_with_the_bills_listed_by_due_date()
    {
        WalletViewModel wallet = Open(new Harness());

        Assert.True(wallet.IsClosed);
        Assert.Equal("R$ 1.100,20", wallet.BalanceText);
        Assert.Equal("Falta pagar R$ 1.317,90 em 3 faturas", wallet.DueLead + wallet.DueAmount + wallet.DueTail);
        Assert.Equal("Dez 2026", wallet.MonthText);
        Assert.Equal(
            [
                "Nubank Platinum | Vence em 2 dias · mínimo R$ 41,25 | R$ 412,50",
                "Banco Exemplo Gold | Vence 20 dez · mínimo R$ 64,00 | R$ 640,00",
                "Bradesco Elo Mais | Vence 8 jan · valor estimado | R$ 265,40",
                "Rico Visa Infinite | Nenhuma fatura aberta | R$ 0,00",
            ],
            wallet.Bills.Select(b => $"{b.Title} | {b.Detail} | {b.AmountText}"));
        Assert.Equal(["Nubank · R$ 780,20", "Bradesco · R$ 320,00"], wallet.Balances.Select(b => b.Text));
        Assert.All(wallet.Items, i => Assert.False(i.IsReachable || i.IsReadable));
    }

    [Fact]
    public void The_opening_says_what_is_left_and_the_page_makes_room_for_the_open_wallet()
    {
        var h = new Harness();
        WalletViewModel wallet = Open(h);

        Assert.Equal(("Falta pagar", "R$ 1.317,90", "em 3 faturas, Dez 2026"), (wallet.DueCaption, wallet.DueHeadline, wallet.DueNote));
        double closed = wallet.StageHeight;
        wallet.TapWalletCommand.Execute(null);
        Assert.True(wallet.StageHeight > closed);

        WalletViewModel empty = Open(h, Samples.EmptyFinance());
        Assert.Equal(("Faturas", "Nada a pagar"), (empty.DueCaption, empty.DueHeadline));
    }

    [Fact]
    public void A_tap_opens_it_a_card_comes_out_and_esc_goes_back()
    {
        WalletViewModel wallet = Open(new Harness());

        wallet.TapWalletCommand.Execute(null);
        Assert.Equal(WalletMode.Fan, wallet.Mode);
        Assert.All(wallet.Items, i => Assert.True(i.IsReachable && i.IsReadable));
        Assert.Equal("card-soon", wallet.Items.MaxBy(i => i.Depth)!.Id);

        wallet.TapCardCommand.Execute("card-late");
        WalletCardItem card = Card(wallet, "card-late");
        Assert.True(wallet.IsFocused);
        Assert.Equal((22, 1, true), (card.Y, card.Scale, card.IsOn));
        Assert.Equal(["card-late"], wallet.Items.Where(i => i.IsReachable).Select(i => i.Id));
        Assert.Equal("Pagar R$ 640,00", wallet.PayText);

        wallet.BackCommand.Execute(null);
        Assert.Equal(WalletMode.Fan, wallet.Mode);
        wallet.BackCommand.Execute(null);
        Assert.True(wallet.IsClosed);
    }

    [Theory]
    [InlineData("2026-11-30", "Venceu há 2 dias", WalletTag.Soon)]
    [InlineData("2026-12-01", "Venceu há 1 dia", WalletTag.Soon)]
    [InlineData("2026-12-02", "Vence hoje", WalletTag.Soon)]
    [InlineData("2026-12-03", "Vence amanhã", WalletTag.Soon)]
    [InlineData("2026-12-05", "Vence em 3 dias", WalletTag.Soon)]
    [InlineData("2026-12-06", "Vence 6 dez", WalletTag.Plain)]
    public void The_mark_says_when_it_is_due(string due, string text, WalletTag tag)
    {
        var bill = new UpcomingBill("b", "Banco Exemplo", "Cartão", due, "2026-11-25", 10m, null);
        WalletViewModel wallet = Open(new Harness(), Samples.EmptyFinance() with
        {
            Cards = [new CardOverview("card", "Banco Exemplo", "Cartão", null, null, 10m, null, bill)],
        });

        Assert.Equal((text, tag), (wallet.Items[0].TagText, wallet.Items[0].Tag));
    }

    [Fact]
    public async Task Paying_takes_the_money_from_the_chosen_bank_and_the_card_goes_to_the_end()
    {
        var h = new Harness();
        WalletViewModel wallet = Open(h);
        int bursts = 0;
        wallet.Paid += (_, _) => bursts++;
        wallet.TapCardCommand.Execute("card-soon");
        int depth = Card(wallet, "card-soon").Depth;

        Task paying = wallet.PayCommand.ExecuteAsync(null);
        Assert.Equal(("Confirmando…", false), (wallet.PayText, wallet.PayCommand.CanExecute(null)));
        wallet.TapWalletCommand.Execute(null);
        Assert.True(wallet.IsFocused);
        h.Time.Advance(WalletViewModel.SettleTime);
        await paying;

        WalletCardItem card = Card(wallet, "card-soon");
        Assert.Equal((true, WalletTag.Paid, "Pago", depth), (card.IsPaid, card.Tag, card.TagText, card.Depth));
        Assert.Equal("Pago na simulação" + Environment.NewLine + "com Nubank", card.Detail);
        Assert.Equal("Desfazer", wallet.PayText);
        Assert.Equal(1, bursts);
        Assert.Equal("R$ 687,70", wallet.BalanceText);
        Assert.Equal(["Nubank · R$ 367,70", "Bradesco · R$ 320,00"], wallet.Balances.Select(b => b.Text));

        h.Time.Advance(WalletViewModel.RestTime);
        await wallet.Resting;

        Assert.Equal(WalletMode.Fan, wallet.Mode);
        Assert.Equal("card-soon", wallet.Items.MinBy(i => i.Depth)!.Id);
        Assert.Equal("Pago", wallet.Bills[^1].AmountText);
    }

    [Fact]
    public async Task A_payment_can_be_taken_back()
    {
        var h = new Harness();
        WalletViewModel wallet = Open(h);
        wallet.TapCardCommand.Execute("card-soon");
        await PayAsync(h, wallet);

        await wallet.PayCommand.ExecuteAsync(null);

        Assert.False(Card(wallet, "card-soon").IsPaid);
        Assert.Equal("R$ 1.100,20", wallet.BalanceText);
        h.Time.Advance(WalletViewModel.RestTime);
        await wallet.Resting;
        Assert.True(wallet.IsFocused);
    }

    [Fact]
    public void A_bank_without_enough_money_does_not_pay_until_there_is_a_test_balance()
    {
        WalletViewModel wallet = Open(new Harness());
        wallet.TapCardCommand.Execute("card-late");

        wallet.Payer = wallet.Balances.Single(b => b.Bank == "Bradesco");
        Assert.Equal(("Faltam R$ 320,00", false), (wallet.PayText, wallet.PayCommand.CanExecute(null)));

        wallet.ToggleTestBalanceCommand.Execute(null);
        Assert.Equal(("Pagar R$ 640,00", true), (wallet.PayText, wallet.PayCommand.CanExecute(null)));
        Assert.Equal(("Saldo de teste nas contas", "R$ 3.100,20"), (wallet.BalanceLabel, wallet.BalanceText));

        wallet.ToggleTestBalanceCommand.Execute(null);
        Assert.Equal(("Saldo nas contas", "R$ 1.100,20"), (wallet.BalanceLabel, wallet.BalanceText));
    }

    [Fact]
    public void A_card_without_a_bill_says_the_free_limit()
    {
        WalletViewModel wallet = Open(new Harness());

        wallet.TapCardCommand.Execute("card-empty");

        Assert.Equal((false, false, "Limite livre: R$ 3.000,00"), (wallet.ShowsPay, wallet.ShowsPayer, wallet.Info));
        Assert.False(wallet.PayCommand.CanExecute(null));
        Assert.Equal("Zerada", Card(wallet, "card-empty").AmountText);
    }

    [Fact]
    public async Task The_same_reading_keeps_the_simulation_and_a_new_bill_starts_it_over()
    {
        var h = new Harness();
        WalletViewModel wallet = Open(h);
        wallet.TapCardCommand.Execute("card-soon");
        await PayAsync(h, wallet);

        wallet.Show(Samples.Finance());
        Assert.True(Card(wallet, "card-soon").IsPaid);

        FinanceOverview other = Samples.Finance();
        wallet.Show(other with { Cards = other.Cards.Skip(1).ToList() });
        Assert.All(wallet.Items, i => Assert.False(i.IsPaid));
        Assert.Equal((3, WalletMode.Fan), (wallet.Items.Count, wallet.Mode));
        Assert.Equal("R$ 1.100,20", wallet.BalanceText);
    }

    [Fact]
    public async Task A_reading_that_arrives_during_a_payment_waits_for_it()
    {
        var h = new Harness();
        WalletViewModel wallet = Open(h);
        wallet.TapCardCommand.Execute("card-soon");
        Task paying = wallet.PayCommand.ExecuteAsync(null);

        FinanceOverview other = Samples.Finance();
        wallet.Show(other with { Cards = other.Cards.Take(1).ToList() });
        Assert.Equal(4, wallet.Items.Count);

        h.Time.Advance(WalletViewModel.SettleTime);
        await paying;
        h.Time.Advance(WalletViewModel.RestTime);
        await wallet.Resting;

        Assert.Equal((1, WalletMode.Fan), (wallet.Items.Count, wallet.Mode));
    }

    [Fact]
    public void Hidden_values_are_masked_everywhere()
    {
        var h = new Harness();
        h.Display.HideValues = true;
        WalletViewModel wallet = Open(h);
        wallet.TapCardCommand.Execute("card-late");

        List<string> texts =
        [
            wallet.BalanceText, wallet.DueLead, wallet.DueAmount, wallet.DueTail, wallet.DueCaption, wallet.DueHeadline, wallet.DueNote, wallet.PayText, wallet.Info,
            .. wallet.Items.SelectMany(i => new[] { i.AmountText, i.Detail, i.SpokenName }),
            .. wallet.Bills.SelectMany(b => new[] { b.AmountText, b.Detail }),
            .. wallet.Balances.Select(b => b.Text),
        ];

        Assert.All(texts, t => Assert.DoesNotMatch(@"\d,\d\d", t));
        Assert.Contains(PtBr.Mask, wallet.BalanceText, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_cards_it_stays_closed()
    {
        WalletViewModel wallet = Open(new Harness(), Samples.EmptyFinance());

        wallet.TapWalletCommand.Execute(null);
        wallet.ToggleTestBalanceCommand.Execute(null);

        Assert.Equal((false, true, "Nenhuma fatura para pagar"), (wallet.HasCards, wallet.IsClosed, wallet.DueLead));
    }

    [Theory]
    [InlineData(WalletMode.Closed, 0, false, 25, 0.88)]
    [InlineData(WalletMode.Closed, 9, false, 10, 0.88)]
    [InlineData(WalletMode.Fan, 0, false, 208, 0.95)]
    [InlineData(WalletMode.Fan, 3, false, 67, 0.884)]
    [InlineData(WalletMode.Focus, 2, true, 22, 1)]
    [InlineData(WalletMode.Focus, 2, false, 307, 0.94)]
    public void Each_card_has_its_place(WalletMode mode, int index, bool isOn, double y, double scale)
    {
        (double placeY, double placeScale) = WalletViewModel.Place(mode, index, 4, isOn);

        Assert.Equal((y, scale), (placeY, Math.Round(placeScale, 6)));
    }

    [Fact]
    public async Task The_finance_page_switches_between_the_summary_and_the_wallet()
    {
        var h = new Harness();
        var finance = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.Finance()), new PayeeRulesViewModel(new FakePayeeRuleEditor()), h.Context);
        finance.ShowWalletCommand.Execute(null);
        Assert.False(finance.ShowsWallet);

        await finance.RefreshAsync();
        Assert.True(finance.ShowsWallet);
        Assert.Equal(4, finance.Wallet.Items.Count);

        finance.ShowSummaryCommand.Execute(null);
        Assert.False(finance.ShowsWallet);
    }

    [Theory]
    [InlineData("Nubank", 0xFF9333C4)]
    [InlineData("Itaú", 0xFFFF8A1F)]
    [InlineData("Banco Inter", 0xFFFF8F2E)]
    [InlineData("Banco Exemplo", 0xFFDFE3EA)]
    [InlineData("Expresso", 0xFFDFE3EA)]
    public void Each_bank_has_its_color(string bank, uint light)
    {
        System.Windows.Media.Color color = BankLook.For(bank).Light;

        Assert.Equal(light, ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B);
    }

    [Fact]
    public void The_easing_starts_and_ends_in_place_and_passes_the_end_a_little()
    {
        BezierEase ease = BezierEase.Of(0.2, 0.95, 0.25, 1.05);

        Assert.Equal((0, 1), (ease.Ease(0), ease.Ease(1)));
        Assert.InRange(Enumerable.Range(1, 99).Max(i => ease.Ease(i / 100.0)), 1.001, 1.02);
        Assert.Equal(0.5, BezierEase.Of(0, 0, 1, 1).Ease(0.5), 3);
    }
}
