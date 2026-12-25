using Mystats.Core.Overview;
using Mystats.Data.Documents;
using Mystats.Data.Overview;

namespace Mystats.Tests.Finance;

public sealed class PayeeRulesTests
{
    private static FinanceTransactionDocument Tx(string payee, string? category) => new() { ProviderId = payee, DescriptionCipher = payee, Category = category };

    private static string?[] Categories(IReadOnlyList<PayeeRule> rules, params FinanceTransactionDocument[] rows) =>
        PayeeCategories.Correct(rows, rules, t => t.DescriptionCipher).Select(t => t.Category).ToArray();

    [Fact]
    public void A_payee_is_the_same_whatever_the_date_and_the_document_number()
    {
        Assert.Equal(Payees.Key("DEBITO - PROVEDOR EXEMPLO 14/02 - N: 111"), Payees.Key("Débito -  Provedor Exemplo   14/03 - n: 9876"));
        Assert.NotEqual(Payees.Key("Provedor Exemplo"), Payees.Key("Mercado Exemplo"));
        Assert.Equal("", Payees.Key(" 12/03 - 99 "));
        Assert.Equal("", Payees.Key(null));
    }

    [Fact]
    public void The_category_of_the_owner_replaces_the_provider_s_for_that_payee_only()
    {
        PayeeRule[] rules = [new("PROVEDOR EXEMPLO 01/02", "Internet", false), new("Assinatura Exemplo", null, true)];

        Assert.Equal(["Internet", "Internet", "Groceries", "Digital services"], Categories(rules,
            Tx("Provedor Exemplo 03/04", "Online bet"),
            Tx("PROVEDOR EXEMPLO", null),
            Tx("Mercado Exemplo", "Groceries"),
            Tx("Assinatura Exemplo", "Digital services")));
    }

    [Fact]
    public void Without_a_category_rule_no_text_is_read()
    {
        FinanceTransactionDocument[] rows = [Tx("a", "Rent")];

        Assert.Same(rows, PayeeCategories.Correct(rows, [new PayeeRule("Assinatura Exemplo", null, true)], _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void A_payee_that_does_not_decrypt_keeps_its_category() =>
        Assert.Equal("Rent", PayeeCategories.Correct([Tx("a", "Rent")], [new PayeeRule("Provedor", "Internet", false)], _ => null).Single().Category);
}
