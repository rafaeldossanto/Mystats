using System.Windows;
using Mystats.App.Controls;
using Mystats.App.Formatting;
using Mystats.App.ViewModels;
using Mystats.Core.Overview;

namespace Mystats.Tests.App;

internal sealed class FakeSubscriptionQuery(SubscriptionOverview value) : ISubscriptionQuery
{
    public SubscriptionOverview Value { get; set; } = value;

    public Exception? Failure { get; set; }

    public Task<SubscriptionOverview> GetAsync(CancellationToken cancellationToken = default) =>
        Failure is null ? Task.FromResult(Value) : Task.FromException<SubscriptionOverview>(Failure);

    // The clock of the harness says 2026-12-02.
    public static SubscriptionOverview Sample(params PayeeRule[] rules) => SubscriptionRules.Find(
        [
            new Charge("NETFLIX.COM", "2026-10-28", 44.90m, "Video streaming"), new Charge("NETFLIX.COM", "2026-11-28", 44.90m, "Video streaming"),
            new Charge("Streaming Exemplo", "2026-11-01", 20m, "Video streaming"), new Charge("Streaming Exemplo", "2026-12-01", 20m, "Video streaming"),
            new Charge("Academia Exemplo", "2026-10-28", 99m, "Gyms and fitness centers"), new Charge("Academia Exemplo", "2026-11-28", 99m, "Gyms and fitness centers"),
            new Charge("Musica Exemplo", "2026-10-03", 21.90m, "Music streaming"), new Charge("Musica Exemplo", "2026-11-03", 21.90m, "Music streaming"),
            new Charge("CLUBE EXEMPLO 14/09", "2026-09-14", 60m, "Shopping"), new Charge("CLUBE EXEMPLO 14/10", "2026-10-14", 60m, "Shopping"),
            new Charge("CLUBE EXEMPLO 14/11", "2026-11-14", 60m, "Shopping"),
        ],
        rules,
        "2026-12-02");
}

public class SubscriptionsViewModelTests
{
    private static (Harness H, FakeSubscriptionQuery Query, FinanceViewModel Finance, SubscriptionsViewModel Model) Rig(FakePayeeRuleEditor? rules = null)
    {
        var h = new Harness();
        var query = new FakeSubscriptionQuery(FakeSubscriptionQuery.Sample());
        var finance = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.Finance()), new PayeeRulesViewModel(rules ?? new FakePayeeRuleEditor()), h.Context);
        return (h, query, finance, new SubscriptionsViewModel(query, h.Display, finance, h.Time));
    }

    private static SubscriptionCell Day(SubscriptionsViewModel model, int day) => model.Sheet!.Cells.Single(c => c.IsInMonth && c.Number == day);

    [Fact]
    public async Task It_reads_after_the_finance_area_and_shows_this_month()
    {
        (_, _, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        Assert.Null(model.Sheet);

        await finance.RefreshAsync();

        Assert.Equal(("Dezembro", "2026", 5), (model.Sheet!.MonthName, model.Sheet.Year, model.Sheet.Weeks));
        Assert.Equal(30, model.Sheet.Cells[0].Number); // Monday, 30 November
        Assert.False(model.Sheet.Cells[0].IsInMonth);
        Assert.True(Day(model, 2).IsToday);
        Assert.True(Day(model, 1) is { HasIcon: true, IsPaid: true });
        Assert.True(Day(model, 3) is { HasIcon: true, IsPaid: false, Behind: null });
        Assert.True(Day(model, 28) is { IsPaid: false, Front: not null, Behind: not null });
        Assert.Equal("4 assinaturas · R$ 185,80 por mês", model.Summary);
    }

    [Fact]
    public async Task The_figure_is_what_is_left_and_the_list_what_comes()
    {
        (_, _, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        await finance.RefreshAsync();

        Assert.Equal(("R$ 165,80", "Falta pagar neste mês", "Próximas"), (model.Total, model.TotalCaption, model.ListTitle));
        Assert.Equal(["Assinatura Musica Exemplo", "Assinatura Academia Exemplo", "Assinatura Netflix"], model.Lines.Select(l => l.Name));
        Assert.Equal(["O banco classifica como Streaming de música, e volta todo mês.", "Serviço conhecido pelo nome."], [model.Lines[0].Reason, model.Lines[2].Reason]);
        Assert.Equal(["Amanhã, 3 de dez", "Segunda-feira, 28 de dez"], model.Lines.Take(2).Select(l => l.DateText));

        model.ToggleSortCommand.Execute(null);
        Assert.Equal("Por valor", model.SortText);
        Assert.Equal(["Assinatura Academia Exemplo", "Assinatura Netflix", "Assinatura Musica Exemplo"], model.Lines.Select(l => l.Name));
    }

    [Fact]
    public async Task Turning_the_sheet_shows_what_is_expected_and_what_was_paid()
    {
        (_, _, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        await finance.RefreshAsync();

        model.NextCommand.Execute(null);
        Assert.Equal(("Janeiro", "2027"), (model.Sheet!.MonthName, model.Sheet.Year));
        Assert.Equal(("R$ 185,80", "Previsto para janeiro"), (model.Total, model.TotalCaption));
        Assert.DoesNotContain(model.Sheet.Cells, c => c.IsToday && c.IsInMonth);

        model.PreviousCommand.Execute(null);
        model.PreviousCommand.Execute(null);
        Assert.Equal(("R$ 185,80", "Pago em novembro", "Cobradas"), (model.Total, model.TotalCaption, model.ListTitle));
        Assert.All(model.Sheet!.Cells.Where(c => c.HasIcon), c => Assert.True(c.IsPaid));
    }

    [Fact]
    public async Task The_calendar_ends_a_year_away_on_both_sides()
    {
        (_, _, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        Assert.False(model.NextCommand.CanExecute(null));
        await finance.RefreshAsync();

        int ahead = 0;
        while (model.NextCommand.CanExecute(null))
        {
            model.NextCommand.Execute(null);
            ahead++;
        }

        int back = 0;
        while (model.PreviousCommand.CanExecute(null))
        {
            model.PreviousCommand.Execute(null);
            back++;
        }

        Assert.Equal((12, 24), (ahead, back));
    }

    [Fact]
    public async Task Hidden_values_leave_no_amount_on_screen()
    {
        (Harness h, _, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        await finance.RefreshAsync();

        h.Display.HideValues = true;

        Assert.Equal(PtBr.Mask, model.Total);
        Assert.All(model.Lines, l => Assert.Equal(PtBr.Mask, l.AmountText));
        Assert.DoesNotContain("R$", model.Summary);
        Assert.False(model.HasSuggestions);
        Assert.All(model.Sheet!.Cells, c => Assert.DoesNotContain("R$", c.Tooltip ?? ""));
    }

    [Fact]
    public async Task The_same_read_keeps_the_same_sheet_and_a_failure_keeps_everything()
    {
        (_, FakeSubscriptionQuery query, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        await finance.RefreshAsync();
        SubscriptionSheet? sheet = model.Sheet;

        query.Value = FakeSubscriptionQuery.Sample();
        await model.RefreshAsync();
        Assert.Same(sheet, model.Sheet);

        query.Failure = new InvalidOperationException("down");
        await model.RefreshAsync();
        Assert.Same(sheet, model.Sheet);
        Assert.True(model.HasLines);
    }

    [Fact]
    public async Task Without_any_subscription_it_says_so()
    {
        (_, FakeSubscriptionQuery query, FinanceViewModel finance, SubscriptionsViewModel model) = Rig();
        query.Value = new SubscriptionOverview("2026-12-02", []);

        await finance.RefreshAsync();

        Assert.False(model.HasLines);
        Assert.Equal("Nenhuma assinatura encontrada nas transações.", model.EmptyText);
        Assert.Equal("R$ 0,00", model.Total);
    }

    [Fact]
    public async Task What_only_looks_like_one_waits_for_the_owner()
    {
        var editor = new FakePayeeRuleEditor();
        editor.Rules.Add(new PayeeRule("Clube Exemplo", "Leisure", false));
        (_, FakeSubscriptionQuery query, FinanceViewModel finance, SubscriptionsViewModel model) = Rig(editor);
        await finance.RefreshAsync();

        SubscriptionSuggestion asked = Assert.Single(model.Suggestions);
        Assert.Equal(("Clube Exemplo", "R$ 60,00 todo dia 14, em 3 meses"), (asked.Name, asked.Detail.Replace('\u00A0', ' ')));
        Assert.StartsWith("4 assinaturas", model.Summary);
        asked.Name = "Clube do Livro";
        await model.RefreshAsync();
        Assert.Equal("Clube do Livro", Assert.Single(model.Suggestions).Name); // a new read keeps what was typed

        query.Value = FakeSubscriptionQuery.Sample(new PayeeRule("Clube Exemplo", "Leisure", false, true, "Clube do Livro"));
        await model.ConfirmCommand.ExecuteAsync(asked);

        Assert.Equal([new PayeeRule("CLUBE EXEMPLO 14/11", "Leisure", false, true, "Clube do Livro")], editor.Rules);
        Assert.False(model.HasSuggestions);
        Assert.Contains(model.Lines, l => l.Name == "Assinatura Clube do Livro");
        Assert.StartsWith("5 assinaturas", model.Summary);
    }

    [Fact]
    public async Task What_the_owner_refuses_is_not_asked_again_and_a_failure_says_so()
    {
        var editor = new FakePayeeRuleEditor { Failure = new InvalidOperationException("mongodb://host.example.com") };
        (_, FakeSubscriptionQuery query, FinanceViewModel finance, SubscriptionsViewModel model) = Rig(editor);
        await finance.RefreshAsync();

        await model.RejectCommand.ExecuteAsync(model.Suggestions[0]);
        Assert.Equal("Não foi possível salvar.", model.AnswerProblem);
        Assert.True(model.HasSuggestions);

        editor.Failure = null;
        query.Value = FakeSubscriptionQuery.Sample(new PayeeRule("Clube Exemplo", null, false, false));
        await model.RejectCommand.ExecuteAsync(model.Suggestions[0]);
        Assert.Equal([new PayeeRule("CLUBE EXEMPLO 14/11", null, false, false)], editor.Rules);
        Assert.False(model.HasSuggestions);
        Assert.Empty(model.AnswerProblem);
    }

    [Fact]
    public void Every_look_has_a_known_service() => Assert.Empty(SubscriptionLook.KnownIds.Except(KnownServices.All.Select(s => s.Id)));

    [Fact]
    public void Every_symbol_sits_in_the_middle_of_its_tile()
    {
        var tile = new Rect(2, 3, 40, 40);
        string[] letters = ["wellhub", "totalpass", "oi", "sky", "starlink", "algar", "brisanet", "desktop", "unifique", "vero"]; // no free symbol here
        foreach (KnownService service in KnownServices.All.Where(s => !letters.Contains(s.Id)))
        {
            SubscriptionLook look = SubscriptionLook.For(service.Id, service.Name);
            Assert.True(look.Symbol is { IsFrozen: true } && look.TileBrush.IsFrozen, service.Id);

            Rect drawn = Rect.Transform(look.Symbol!.Bounds, SubscriptionIcon.Fit(look.Symbol.Bounds, tile, look.Share));

            Assert.True(tile.Contains(Rect.Inflate(drawn, -0.01, -0.01)), service.Id);
            Assert.Equal(40 * look.Share, Math.Max(drawn.Width, drawn.Height), 6);
            Assert.Equal((22, 23), (Math.Round(drawn.X + (drawn.Width / 2), 6), Math.Round(drawn.Y + (drawn.Height / 2), 6)));
        }
    }

    [Fact]
    public void A_payee_nobody_knows_gets_its_letter_and_keeps_its_color()
    {
        SubscriptionLook look = SubscriptionLook.For(null, "Clube Exemplo 12/03");

        Assert.Null(look.Symbol);
        Assert.Equal("C", look.Letter);
        Assert.Equal(look.Tile, SubscriptionLook.For(null, "CLUBE EXEMPLO 14/04").Tile);
    }

    [Fact]
    public void The_sheet_starts_flat_rolls_up_and_ends_over_the_wire()
    {
        Assert.Equal((1, 0), PageCurl.At(0));
        (double edge, double roll) = PageCurl.At(0.5);
        Assert.InRange(edge, 0.2, 0.35);
        Assert.InRange(roll, 0.3, 0.45);
        (edge, roll) = PageCurl.At(1);
        Assert.True(edge < 0 && Math.Abs(roll) < 0.001);

        // The lower edge only goes up.
        double before = 1;
        for (double t = 0.02; t <= 1; t += 0.02)
        {
            double now = PageCurl.At(t).Edge;
            Assert.True(now <= before + 0.0001, $"{t}");
            before = now;
        }
    }
}
