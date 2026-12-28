using Mystats.Core.Overview;

namespace Mystats.Tests.Overview;

public class SubscriptionRulesTests
{
    private const string Today = "2026-12-17";

    private static IEnumerable<Charge> On(string label, decimal amount, string? category, params string[] days) =>
        days.Select(d => new Charge(label, d, amount, category));

    private static IReadOnlyList<Subscription> Find(params IEnumerable<Charge>[] charges) => Overview(charges).Items;

    private static SubscriptionOverview Overview(params IEnumerable<Charge>[] charges) => SubscriptionRules.Find(charges.SelectMany(c => c), [], Today);

    private static SubscriptionOverview Said(PayeeRule rule, params IEnumerable<Charge>[] charges) => SubscriptionRules.Find(charges.SelectMany(c => c), [rule], Today);

    [Fact]
    public void A_monthly_plan_is_found_and_comes_back_on_its_day()
    {
        Subscription found = Assert.Single(Find(On("Streaming Exemplo 11/12", 39.90m, "Video streaming", "2026-11-12", "2026-12-12")));

        Assert.Equal(("streaming exemplo", 12, 39.90m, "2027-01-12"), (found.Id, found.BillingDay, found.Amount, found.NextDay));
        Assert.Null(found.Service);
        Assert.Equal(2, found.Charges.Count);
    }

    [Fact]
    public void A_known_service_gets_its_name()
    {
        Subscription found = Assert.Single(Find(On("NETFLIX.COM SAO PAULO", 44.90m, null, "2026-10-28", "2026-11-28")));

        Assert.Equal(("netflix", "Netflix", "2026-12-28"), (found.Service, found.Name, found.NextDay));
        Assert.Equal(("Assinatura Netflix", "NETFLIX.COM SAO PAULO", SubscriptionSource.Service), (found.Title, found.Payee, found.Source));
    }

    [Theory]
    [InlineData("ultima loja", null)]
    [InlineData("tim celular", "tim")]
    [InlineData("dl google youtubepremium", "youtube")]
    [InlineData("google one", "google-one")]
    [InlineData("google storage", "google-one")]
    [InlineData("apple com bill", "apple")]
    [InlineData("claude ai subscription", "claude")]
    [InlineData("maximo atacado", null)]
    [InlineData("anthropic", "claude")]
    [InlineData("unifique telecomunicacoes s a", "unifique")]
    [InlineData("loja de desktop e notebook", null)]
    public void A_service_is_known_by_whole_words(string key, string? service) => Assert.Equal(service, KnownServices.Find(key)?.Id);

    [Fact]
    public void A_service_has_one_name_and_its_plan_comes_before_its_store()
    {
        foreach (IGrouping<string, KnownService> service in KnownServices.All.GroupBy(s => s.Id))
        {
            Assert.Single(service.Select(s => s.Name).Distinct());
            Assert.True(service.Count() == 1 || service.Select(s => s.Kind).SequenceEqual([ServiceKind.Plan, ServiceKind.Store]), service.Key);
        }
    }

    [Fact]
    public void One_charge_is_enough_for_a_service_that_only_sells_plans()
    {
        Subscription found = Assert.Single(Find(On("NETFLIX.COM", 44.90m, null, "2026-12-05")));
        Assert.Equal(("Assinatura Netflix", 5, "2027-01-05"), (found.Title, found.BillingDay, found.NextDay));

        SubscriptionOverview store = Overview(On("GOOGLE LOJA", 30m, "Digital services", "2026-12-05"));
        Assert.Empty(store.Items);
        Assert.Empty(store.ToConfirm);
    }

    [Fact]
    public void A_wrong_category_does_not_hide_a_known_service()
    {
        Subscription found = Assert.Single(Find(On("BOLETO UNIFIQUE 08/11", 89m, "Groceries", "2026-11-08", "2026-12-08")));

        Assert.Equal(("Assinatura Unifique", SubscriptionSource.Service), (found.Title, found.Source));
    }

    [Fact]
    public void Money_sent_to_somebody_with_the_name_of_a_service_is_only_a_guess()
    {
        SubscriptionOverview found = Overview(On("PIX ENVIADO CLARO EXEMPLO", 500m, "Transfer - PIX", "2026-10-10", "2026-11-10", "2026-12-10"));

        Assert.Empty(found.Items);
        Assert.Single(found.ToConfirm);
    }

    [Fact]
    public void What_only_looks_like_one_is_asked_and_counts_nowhere()
    {
        SubscriptionOverview found = Overview(On("CLUBE EXEMPLO 10/12", 60m, "Shopping", "2026-10-10", "2026-11-10", "2026-12-10"));

        Assert.Empty(found.Items);
        Assert.Equal(0m, found.MonthlyTotal);
        Assert.Empty(SubscriptionRules.Month(found, new DateOnly(2026, 12, 1)));
        Subscription asked = Assert.Single(found.ToConfirm);
        Assert.Equal(("Clube Exemplo", "CLUBE EXEMPLO 10/12", SubscriptionSource.Guess), (asked.Name, asked.Payee, asked.Source));
    }

    [Fact]
    public void The_owner_has_the_last_word()
    {
        IEnumerable<Charge> club = On("CLUBE EXEMPLO 10/12", 60m, "Rent", "2026-12-10");
        Subscription found = Assert.Single(Said(new PayeeRule("Clube Exemplo", null, false, true, "Clube do Livro"), club).Items);
        Assert.Equal(("Assinatura Clube do Livro", SubscriptionSource.Owner, "2027-01-10"), (found.Title, found.Source, found.NextDay));

        SubscriptionOverview no = Said(new PayeeRule("Netflix.com", null, false, false), On("NETFLIX.COM", 44.90m, null, "2026-11-05", "2026-12-05"));
        Assert.Empty(no.Items);
        Assert.Empty(no.ToConfirm);
        Assert.Empty(Said(new PayeeRule("Plano Exemplo", null, true, false), On("Plano Exemplo", 1200m, null, "2026-05-02")).Items);
    }

    [Fact]
    public void A_bill_that_varies_is_one_subscription_when_the_owner_says_so()
    {
        Subscription found = Assert.Single(Said(
            new PayeeRule("Servidor Exemplo", null, false, true),
            On("Servidor Exemplo", 20m, "Digital services", "2026-09-14", "2026-11-17"), On("Servidor Exemplo", 27m, "Digital services", "2026-10-21"),
            On("Servidor Exemplo", 33m, "Digital services", "2026-12-06")).Items);

        Assert.Equal((4, 33m), (found.Charges.Count, found.Amount));
        Assert.Equal("servidor exemplo", found.Id);
    }

    [Fact]
    public void The_bill_of_a_carrier_can_vary_and_what_a_store_sells_cannot()
    {
        static IEnumerable<Charge> Varies(string label, string? category) =>
            [.. On(label, 61m, category, "2026-10-10"), .. On(label, 75m, category, "2026-11-10"), .. On(label, 93m, category, "2026-12-10")];

        Subscription found = Assert.Single(Find(Varies("VIVO MOVEL", "Mobile")));
        Assert.Equal(("Assinatura Vivo", 93m, "2027-01-10"), (found.Title, found.Amount, found.NextDay));
        Assert.Single(Find(Varies("PROVEDOR EXEMPLO", "Internet")));

        SubscriptionOverview store = Overview(Varies("GOOGLE LOJA", "Digital services"));
        Assert.Empty(store.Items);
        Assert.Empty(store.ToConfirm);
    }

    [Fact]
    public void Another_plan_brings_its_own_day_and_a_dearer_price_does_not()
    {
        Subscription upgraded = Assert.Single(Find(
            On("NOTION EXEMPLO", 40m, "Digital services", "2026-10-22", "2026-11-22"), On("NOTION EXEMPLO", 96m, "Digital services", "2026-12-09")));
        Assert.Equal((9, 96m, "2027-01-09"), (upgraded.BillingDay, upgraded.Amount, upgraded.NextDay));

        Subscription dearer = Assert.Single(Find(
            On("NETFLIX.COM", 44.90m, null, "2026-10-04", "2026-11-04"), On("NETFLIX.COM", 59.90m, null, "2026-12-06")));
        Assert.Equal((4, 59.90m, "2027-01-04"), (dearer.BillingDay, dearer.Amount, dearer.NextDay));
    }

    [Theory]
    [InlineData("PIX QR CODE DINAMICO - DES  CLUBE EXEMPLO S.A.     14/11 - DOCTO: 123456", "Clube Exemplo S.A.")]
    [InlineData("COMPRA CARTAO VISA - ESCOLA DE MUSICA - DOCTO: 12", "Escola de Musica")]
    [InlineData("Assinatura Exemplo 20/11", "Exemplo")]
    [InlineData("Loja Exemplo", "Loja Exemplo")]
    [InlineData("DESPACHANTE EXEMPLO", "Despachante Exemplo")]
    [InlineData("PAG*", "PAG*")]
    public void A_payee_loses_what_the_bank_writes_around_it(string label, string name) => Assert.Equal(name, Payees.ShortName(label));

    [Fact]
    public void A_new_price_is_still_the_same_plan()
    {
        Subscription found = Assert.Single(Find(
            On("Streaming Exemplo", 39.90m, "Video streaming", "2026-09-12", "2026-10-12"),
            On("Streaming Exemplo", 55.90m, "Video streaming", "2026-11-12", "2026-12-12")));

        Assert.Equal(55.90m, found.Amount);
        Assert.Equal(4, found.Charges.Count);
    }

    [Fact]
    public void One_store_can_charge_several_plans()
    {
        IReadOnlyList<Subscription> found = Find(
            On("LOJA DE APPS", 10m, "Digital services", "2026-10-03", "2026-11-03", "2026-12-03"),
            On("LOJA DE APPS", 35m, "Digital services", "2026-10-20", "2026-11-20"));

        Assert.Equal([(3, 10m, "2027-01-03"), (20, 35m, "2026-12-20")], found.Select(s => (s.BillingDay, s.Amount, s.NextDay)));
        Assert.Equal(2, found.Select(s => s.Id).Distinct().Count());
    }

    [Theory]
    [InlineData("Rent")]
    [InlineData("Electricity")]
    [InlineData("Transfer - PIX")]
    [InlineData("Groceries")]
    [InlineData("Loans")]
    public void What_leaves_every_month_is_not_always_a_subscription(string category) =>
        Assert.Empty(Overview(On("Exemplo", 100m, category, "2026-09-10", "2026-10-10", "2026-11-10", "2026-12-10")) is var found ? found.Items.Concat(found.ToConfirm) : []);

    [Fact]
    public void An_unknown_payee_needs_three_months()
    {
        Assert.Empty(Overview(On("Clube Exemplo", 60m, "Shopping", "2026-11-10", "2026-12-10")).ToConfirm);
        Assert.Single(Overview(On("Clube Exemplo", 60m, "Shopping", "2026-10-10", "2026-11-10", "2026-12-10")).ToConfirm);
    }

    [Fact]
    public void Purchases_that_vary_or_repeat_in_the_month_are_not_a_plan()
    {
        Assert.Empty(Overview(
            On("Loja Exemplo", 60m, "Shopping", "2026-09-10"), On("Loja Exemplo", 140m, "Shopping", "2026-10-10"),
            On("Loja Exemplo", 25m, "Shopping", "2026-11-10"), On("Loja Exemplo", 310m, "Shopping", "2026-12-10")).ToConfirm);
        Assert.Empty(Find(On("Aula Exemplo", 50m, "Online courses", "2026-11-05", "2026-11-12", "2026-11-19", "2026-11-26", "2026-12-03", "2026-12-10")));
    }

    [Fact]
    public void A_plan_that_stopped_is_gone() =>
        Assert.Empty(Find(On("Streaming Exemplo", 39.90m, "Video streaming", "2026-08-12", "2026-09-12", "2026-10-12")));

    [Fact]
    public void A_charge_that_came_a_day_early_counts_for_its_own_month()
    {
        Subscription found = Assert.Single(Find(On("Streaming Exemplo", 39.90m, "Video streaming", "2026-09-01", "2026-10-01", "2026-11-01", "2026-11-30")));

        Assert.Equal((1, "2027-01-01"), (found.BillingDay, found.NextDay));
    }

    [Fact]
    public void The_last_day_of_the_month_follows_shorter_months()
    {
        SubscriptionOverview overview = Overview(On("Streaming Exemplo", 39.90m, "Video streaming", "2026-08-31", "2026-09-30", "2026-10-31", "2026-11-30"));

        Assert.Equal("2026-12-31", Assert.Single(SubscriptionRules.Month(overview, new DateOnly(2026, 12, 1))).Day);
        Assert.Equal("2027-02-28", Assert.Single(SubscriptionRules.Month(overview, new DateOnly(2027, 2, 1))).Day);
    }

    [Fact]
    public void This_month_has_what_was_paid_and_what_is_to_come()
    {
        SubscriptionOverview overview = Overview(
            On("Streaming Exemplo", 39.90m, "Video streaming", "2026-11-12", "2026-12-12"),
            On("Musica Exemplo", 21.90m, "Music streaming", "2026-10-18", "2026-11-18"));

        IReadOnlyList<SubscriptionEvent> december = SubscriptionRules.Month(overview, new DateOnly(2026, 12, 9));
        Assert.Equal([("2026-12-12", true), ("2026-12-18", false)], december.Select(e => (e.Day, e.IsPaid)));
        Assert.Equal(21.90m, december.Where(e => !e.IsPaid).Sum(e => e.Amount));

        Assert.All(SubscriptionRules.Month(overview, new DateOnly(2027, 1, 1)), e => Assert.False(e.IsPaid));
        Assert.All(SubscriptionRules.Month(overview, new DateOnly(2026, 11, 1)), e => Assert.True(e.IsPaid));
        Assert.Equal(61.80m, overview.MonthlyTotal);
    }

    [Fact]
    public void A_charge_the_bank_has_not_shown_yet_stays_on_its_day()
    {
        SubscriptionOverview overview = Overview(On("Streaming Exemplo", 39.90m, "Video streaming", "2026-10-15", "2026-11-15"));

        SubscriptionEvent late = Assert.Single(SubscriptionRules.Month(overview, new DateOnly(2026, 12, 1)));
        Assert.Equal(("2026-12-15", false), (late.Day, late.IsPaid));
    }

    [Fact]
    public void An_annual_plan_shows_only_in_its_month()
    {
        SubscriptionOverview overview = Said(new PayeeRule("Plano Exemplo", null, true), On("Plano Exemplo", 1200m, "Digital services", "2026-05-02"));

        Assert.Equal(("2027-05-02", 100m), (Assert.Single(overview.Items).NextDay, overview.MonthlyTotal));
        Assert.Empty(SubscriptionRules.Month(overview, new DateOnly(2027, 4, 1)));
        Assert.Equal("2027-05-02", Assert.Single(SubscriptionRules.Month(overview, new DateOnly(2027, 5, 1))).Day);
        Assert.True(Assert.Single(SubscriptionRules.Month(overview, new DateOnly(2026, 5, 1))).IsPaid);
    }
}
