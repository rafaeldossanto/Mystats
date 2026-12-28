using Mystats.App.ViewModels;
using Mystats.Core.Overview;

namespace Mystats.Tests.App;

public sealed class PayeeRulesViewModelTests
{
    private static readonly PayeeOption Provider = new("PROVEDOR EXEMPLO 14/11", "Online bet", "2026-11-14", 99.9m);
    private static readonly PayeeOption Plan = new("Assinatura Exemplo", "Digital services", "2026-11-20", 600m);

    private static async Task<(FakePayeeRuleEditor Editor, PayeeRulesViewModel Rules)> OpenAsync(params PayeeRule[] known)
    {
        var editor = new FakePayeeRuleEditor { Payees = [Plan, Provider] };
        editor.Rules.AddRange(known);
        var rules = new PayeeRulesViewModel(editor);
        await rules.ToggleCommand.ExecuteAsync(null);
        return (editor, rules);
    }

    [Fact]
    public void Nothing_is_read_before_the_owner_opens_it()
    {
        var editor = new FakePayeeRuleEditor();
        var rules = new PayeeRulesViewModel(editor);

        Assert.False(rules.IsOpen);
        Assert.Equal(0, editor.Reads);
        Assert.Null(rules.Categories[0].Name);
        Assert.All(rules.Categories.Skip(1), c => Assert.NotNull(c.Name));
        Assert.Equal(rules.Categories.Count, rules.Categories.Select(c => c.Text).Distinct().Count());
    }

    [Fact]
    public async Task A_category_is_stored_by_the_provider_s_name_and_the_page_is_told()
    {
        (FakePayeeRuleEditor editor, PayeeRulesViewModel rules) = await OpenAsync();
        int changes = 0;
        rules.Changed += (_, _) => changes++;
        Assert.Equal("Assinatura Exemplo · Serviços digitais · R$ 600,00 em 20/11", rules.Payees[0].Text.Replace('\u00A0', ' '));
        Assert.False(rules.SaveCommand.CanExecute(null));

        rules.SelectedPayee = rules.Payees[1];
        rules.SelectedCategory = rules.Categories.Single(c => c.Text == "Internet");
        await rules.SaveCommand.ExecuteAsync(null);

        Assert.Equal([new PayeeRule("PROVEDOR EXEMPLO 14/11", "Internet", false)], editor.Rules);
        Assert.Equal(1, changes);
        Assert.Equal([new PayeeRuleRow("PROVEDOR EXEMPLO 14/11", "Internet")], rules.Rules);
        Assert.Null(rules.SelectedPayee);
        Assert.StartsWith("Salvo", rules.Message);
    }

    [Fact]
    public async Task Picking_a_payee_starts_from_what_was_already_said_about_it()
    {
        (FakePayeeRuleEditor editor, PayeeRulesViewModel rules) = await OpenAsync(new PayeeRule("Provedor Exemplo", "Internet", false));

        rules.SelectedPayee = rules.Payees[1];
        Assert.Equal("Internet", rules.SelectedCategory.Name);
        rules.IsAnnual = true;
        await rules.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Internet · cobrança anual", Assert.Single(rules.Rules).Detail);

        await rules.RemoveCommand.ExecuteAsync(rules.Rules[0]);
        Assert.Empty(editor.Rules);
        Assert.Empty(rules.Rules);
    }

    [Fact]
    public async Task A_payee_can_be_said_to_be_a_subscription_with_a_name()
    {
        (FakePayeeRuleEditor editor, PayeeRulesViewModel rules) = await OpenAsync();
        rules.SelectedPayee = rules.Payees[1];
        Assert.False(rules.HasName);
        rules.SelectedSubscription = rules.SubscriptionChoices[1];
        Assert.True(rules.HasName);
        rules.SubscriptionName = " Internet ";
        await rules.SaveCommand.ExecuteAsync(null);
        Assert.Equal([new PayeeRule("PROVEDOR EXEMPLO 14/11", null, false, true, "Internet")], editor.Rules);
        Assert.Equal("Assinatura Internet", Assert.Single(rules.Rules).Detail);

        rules.SelectedPayee = rules.Payees[1];
        Assert.Equal("Internet", rules.SubscriptionName);
        rules.SelectedSubscription = rules.SubscriptionChoices[2];
        await rules.SaveCommand.ExecuteAsync(null);
        Assert.Equal([new PayeeRule("PROVEDOR EXEMPLO 14/11", null, false, false)], editor.Rules);
        Assert.Equal("não é assinatura", Assert.Single(rules.Rules).Detail);
    }

    [Fact]
    public async Task Saying_nothing_is_not_stored_and_a_failure_shows_no_data()
    {
        (FakePayeeRuleEditor editor, PayeeRulesViewModel rules) = await OpenAsync();
        rules.SelectedPayee = rules.Payees[0];
        await rules.SaveCommand.ExecuteAsync(null);
        Assert.Empty(editor.Rules);
        Assert.Equal("Escolha uma categoria, marque como anual ou diga se é assinatura.", rules.Message);

        editor.Failure = new InvalidOperationException("mongodb://host.example.com");
        rules.IsAnnual = true;
        await rules.SaveCommand.ExecuteAsync(null);
        Assert.Equal("Não foi possível salvar.", rules.Message);
    }

    [Fact]
    public async Task The_finance_page_names_the_categories_like_the_list_to_pick()
    {
        var h = new Harness();
        FinanceOverview overview = Samples.Finance() with
        {
            SpendingByCategory = [new CategorySpending("Eating out", 80m, 0m), new CategorySpending(null, 10m, 0m)],
            TopExpenses = [new TopExpense("2026-12-01", 80m, "COMPRA EXEMPLO", null, "Eating out")],
        };
        var finance = new FinanceViewModel(new FakeQuery<FinanceOverview>(overview), new PayeeRulesViewModel(new FakePayeeRuleEditor()), h.Context);

        await finance.RefreshAsync();

        Assert.Equal(["Restaurantes", "Sem categoria"], finance.Categories.Select(c => c.Name));
        Assert.Equal("Restaurantes", finance.TopExpenses[0].Category);
    }

    [Fact]
    public async Task The_finance_page_reads_again_after_a_change()
    {
        var h = new Harness();
        var query = new FakeQuery<FinanceOverview>(Samples.Finance());
        var finance = new FinanceViewModel(query, new PayeeRulesViewModel(new FakePayeeRuleEditor { Payees = [Plan] }), h.Context);
        await finance.PayeeRules.ToggleCommand.ExecuteAsync(null);
        Assert.Equal(0, query.Calls);

        finance.PayeeRules.SelectedPayee = finance.PayeeRules.Payees[0];
        finance.PayeeRules.IsAnnual = true;
        await finance.PayeeRules.SaveCommand.ExecuteAsync(null);

        Assert.Equal(1, query.Calls);
    }
}
