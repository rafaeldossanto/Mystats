using Mystats.App.Formatting;
using Mystats.App.ViewModels;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Overview;

namespace Mystats.Tests.App;

public class AreaStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 15, 0, 0, TimeSpan.Zero);

    private static SourceStatus Status(string id, SourceState state, DateTimeOffset? last = null, string? message = null) =>
        new(id, state, last, null, null, message, 0);

    private static AreaStatus Evaluate(string[] ids, MystatsSettings settings, params SourceStatus[] statuses) =>
        AreaStatus.Evaluate(ids, statuses.ToDictionary(s => s.SourceId), settings, Now);

    [Fact]
    public void Demo_mode_wins() =>
        Assert.Equal(AreaStatusKind.Demo, Evaluate([SourceIds.Ai], new MystatsSettings { DemoMode = true }).Kind);

    [Fact]
    public void No_collector_means_not_configured_with_a_shortcut()
    {
        AreaStatus status = Evaluate([SourceIds.Ai], new MystatsSettings());
        Assert.Equal("não configurado", status.Text);
        Assert.True(status.OffersSettings);
    }

    [Fact]
    public void An_unauthorized_source_says_to_sign_in_again_and_offers_settings()
    {
        var failed = new SourceStatus(SourceIds.Health, SourceState.Error, Now.AddDays(-1), null, CollectorErrorKind.Unauthorized, "Entre de novo.", 1);

        AreaStatus status = Evaluate([SourceIds.Health], new MystatsSettings(), failed);

        Assert.Equal(AreaStatusKind.Error, status.Kind);
        Assert.Equal("Entre de novo.", status.Text);
        Assert.True(status.OffersSettings);
    }

    [Fact]
    public void Ok_shows_the_age() =>
        Assert.Equal("atualizado há 5 min", Evaluate([SourceIds.Ai], new MystatsSettings(), Status(SourceIds.Ai, SourceState.Ok, Now.AddMinutes(-5))).Text);

    [Fact]
    public void Running_error_and_disabled()
    {
        var settings = new MystatsSettings();
        Assert.Equal("atualizando…", Evaluate([SourceIds.Ai], settings, Status(SourceIds.Ai, SourceState.Running)).Text);
        Assert.Equal("erro: Sem rede.", Evaluate([SourceIds.Ai], settings, Status(SourceIds.Ai, SourceState.Error, null, "Sem rede.")).Text);
        Assert.Equal("desligado", Evaluate([SourceIds.Ai], settings, Status(SourceIds.Ai, SourceState.Disabled)).Text);
    }

    [Fact]
    public void Several_sources_are_combined_by_priority()
    {
        string[] ids = [SourceIds.SitesAnalytics, SourceIds.SitesUptime];
        AreaStatus status = Evaluate(
            ids,
            new MystatsSettings(),
            Status(SourceIds.SitesAnalytics, SourceState.Ok, Now.AddMinutes(-30)),
            Status(SourceIds.SitesUptime, SourceState.Error, null, "Falhou."));
        Assert.Equal(AreaStatusKind.Error, status.Kind);
    }
}

public class AreaViewModelTests
{
    [Fact]
    public async Task Finance_projects_money_and_the_card()
    {
        var h = new Harness();
        var vm = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.Finance()), new PayeeRulesViewModel(new FakePayeeRuleEditor()), h.Context);

        await vm.RefreshAsync();

        Assert.True(vm.HasData);
        Assert.True(vm.IsLoaded);
        Assert.Equal("R$ 11.200,50", vm.NetWorthText);
        Assert.Equal("R$ 11.200,50", vm.CardHeadline);
        Assert.Equal("+20% vs. mês anterior", vm.SpendingDeltaText);
        Assert.Equal(Tone.Warning, vm.SpendingDeltaTone);
        Assert.Contains("vence 05/12 (em 3 dias)", vm.UpcomingBills[0].DueText);
        Assert.Equal("Sem categoria", vm.Categories[1].Name);
        // Both months on one scale: 500 is the largest value shown.
        Assert.Equal([(1, 0.8), (0.2, 0)], vm.Categories.Select(c => (c.Share, c.PreviousShare)));
        Assert.Same(vm.CardLines[0], vm.FirstLine);
        Assert.Same(vm.CardLines[1], vm.SecondLine);
        Assert.Single(vm.TopExpenses);
        Assert.Equal(6, vm.CardLines.Count);
        Assert.NotEmpty(vm.CardSpark);

        Assert.True(vm.HasInvestments);
        InvestmentRow stock = vm.Investments[1];
        Assert.Equal("Ação Exemplo · EXMP3", stock.Title);
        Assert.Equal("10 ações × R$ 24,80 · preço médio R$ 21,40", stock.Detail);
        Assert.Equal(("R$ 248,00", "+R$ 34,00", Tone.Good), (stock.BalanceText, stock.ResultText, stock.ResultTone));
        Assert.Equal(("Renda fixa · vence 01/06", "+R$ 252,00"), (vm.Investments[0].Detail, vm.Investments[0].ResultText));
        Assert.Equal(("Compra · EXMP3", "10 cotas × R$ 21,40 · taxas R$ 4,90", "R$ 214,00"),
            (vm.InvestmentMoves[0].Title, vm.InvestmentMoves[0].Detail, vm.InvestmentMoves[0].AmountText));
        Assert.Null(vm.InvestmentMoves[1].Detail);
    }

    [Fact]
    public async Task Hide_values_masks_money_and_restores_it()
    {
        var h = new Harness();
        var vm = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.Finance()), new PayeeRulesViewModel(new FakePayeeRuleEditor()), h.Context);
        await vm.RefreshAsync();

        await h.Display.SetAsync(true);

        Assert.Equal(PtBr.Mask, vm.NetWorthText);
        Assert.Equal(PtBr.Mask, vm.CardHeadline);
        Assert.Equal(PtBr.Mask, vm.TopExpenses[0].AmountText);
        Assert.DoesNotContain("EXEMPLO", vm.TopExpenses[0].Description);
        Assert.Equal((PtBr.Mask, PtBr.Mask), (vm.Investments[1].Detail, vm.Investments[1].BalanceText));
        Assert.Equal((PtBr.Mask, PtBr.Mask), (vm.InvestmentMoves[0].Detail, vm.InvestmentMoves[0].AmountText));
        Assert.True(h.Settings.Current.HideValues);

        await h.Display.SetAsync(false);
        Assert.Equal("R$ 11.200,50", vm.NetWorthText);
    }

    [Fact]
    public async Task Empty_finance_shows_the_empty_state()
    {
        var h = new Harness();
        var vm = new FinanceViewModel(new FakeQuery<FinanceOverview>(Samples.EmptyFinance()), new PayeeRulesViewModel(new FakePayeeRuleEditor()), h.Context);
        Assert.False(vm.ShowEmpty);

        await vm.RefreshAsync();

        Assert.False(vm.HasData);
        Assert.True(vm.ShowEmpty);
    }

    [Fact]
    public async Task Ai_meters_use_the_limit_colors()
    {
        Assert.Equal(Tone.Accent, AiViewModel.ToneFor(70));
        Assert.Equal(Tone.Warning, AiViewModel.ToneFor(70.1));
        Assert.Equal(Tone.Warning, AiViewModel.ToneFor(90));
        Assert.Equal(Tone.Bad, AiViewModel.ToneFor(90.1));

        var h = new Harness();
        var vm = new AiViewModel(new FakeQuery<AiOverview>(Samples.Ai()), h.Context);
        await vm.RefreshAsync();

        AiProviderBlock claude = vm.Providers[0];
        Assert.Equal("Claude", claude.Name);
        Assert.Equal("900 mil", claude.TokensTodayText);
        Assert.Equal(Tone.Warning, claude.FiveHour.Tone);
        Assert.Equal("reinicia em 2 h 30 min (17:30)", claude.FiveHour.ResetText);
        Assert.Equal("US$ 12,50", claude.CostPerMillionText);
        Assert.Equal("1,2 mi", vm.CardHeadline);
        Assert.Contains("Claude 75%", vm.CardLines[0].Value);
        Assert.Null(vm.Providers[1].FiveHour.Percent);
    }

    [Fact]
    public async Task Ai_shows_thirty_days_per_ai_in_a_chart_a_table_and_a_summary()
    {
        static IReadOnlyList<DailyPoint<long>> Month(Func<int, long> value) =>
            Enumerable.Range(0, 30).Select(i => new DailyPoint<long>(DayKey.AddDays("2026-11-03", i), value(i))).ToList();

        // Claude every day (1 000, and 5 000 on 2026-11-20); Codex only the last 3 days (2 000 each).
        IReadOnlyList<DailyPoint<long>> claudeDays = Month(i => i == 17 ? 5_000 : 1_000);
        IReadOnlyList<DailyPoint<long>> codexDays = Month(i => i >= 27 ? 2_000 : 0);
        IReadOnlyList<DailyPoint<long>> total = Month(i => claudeDays[i].Value + codexDays[i].Value);
        AiOverview sample = Samples.Ai();
        AiOverview overview = sample with
        {
            Total = sample.Total with { Last30Days = total },
            Providers = [sample.Providers[0] with { Last30Days = claudeDays }, sample.Providers[1] with { Last30Days = codexDays }],
        };
        var h = new Harness();
        var vm = new AiViewModel(new FakeQuery<AiOverview>(overview), h.Context);
        await vm.RefreshAsync();

        Assert.Equal(["Claude", "Codex"], vm.UsageChart.Series.Select(s => s.Name));
        Assert.Equal(30, vm.UsageChart.Labels.Count);
        Assert.Equal(vm.UsageRows.Select(r => r.Color), vm.UsageChart.Series.Select(s => s.Color));

        AiUsageRow claude = vm.UsageRows[0];
        Assert.Equal("34 mil", claude.MonthText);
        Assert.Equal("30 de 30", claude.ActiveDaysText);
        Assert.StartsWith("5 mil · ", claude.PeakText, StringComparison.Ordinal);
        AiUsageRow codex = vm.UsageRows[1];
        Assert.Equal("3 de 30", codex.ActiveDaysText);
        Assert.Equal("2 mil", codex.AverageText);
        Assert.Equal(1, claude.Share + codex.Share, 6);

        Assert.Equal(["Hoje", "Últimos 7 dias", "Últimos 30 dias", "Maior dia", "Dias com uso"], vm.Summary.Select(s => s.Label));
        Assert.Equal("30 de 30", vm.Summary[4].Value);
        Assert.Equal("30 dias seguidos", vm.Summary[4].Caption);
    }

    [Fact]
    public async Task Sites_count_up_down_and_warn_about_the_certificate()
    {
        var h = new Harness();
        var vm = new SitesViewModel(new FakeQuery<SitesOverview>(Samples.Sites()), new FakeSales(), h.Context);
        await vm.RefreshAsync();

        Assert.Equal(SiteState.Up, vm.Sites[0].State);
        Assert.Equal(SiteState.Down, vm.Sites[1].State);
        Assert.Equal(SiteState.Unknown, vm.Sites[2].State);
        Assert.Equal(Tone.Warning, vm.Sites[0].CertificateTone);
        Assert.Equal(Tone.Neutral, vm.Sites[1].CertificateTone);
        Assert.Equal("1 de 3", vm.CardHeadline);
        Assert.Equal("50", vm.CardLines[0].Value);
        Assert.Contains(vm.CardLines, l => l.Label == "Fora do ar" && l.Value == "Site B");
    }

    private static SiteOverview Site(string id, string name, bool? up = true, int? certificateDays = 60) => new(
        id, name, $"https://{id}.example.com", up is { } isUp ? new SiteCheckSummary(DateTimeOffset.UnixEpoch, isUp, isUp ? 200 : null, isUp ? 120 : null) : null,
        certificateDays, 99, 10, 70, 300, [new DailyPoint<long?>("2026-12-02", 10)]);

    private static async Task<(SitesViewModel Vm, FakeQuery<SitesOverview> Query)> SitesPage(params SiteOverview[] sites)
    {
        var query = new FakeQuery<SitesOverview>(new SitesOverview(null, null, sites));
        var vm = new SitesViewModel(query, new FakeSales(), new Harness().Context);
        await vm.RefreshAsync();
        return (vm, query);
    }

    [Fact]
    public async Task Without_a_sale_no_page_says_anything_about_sales()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("loja", "Loja"), Site("blog", "Blog"));

        Assert.False(vm.Money.HasSales);
        Assert.All(vm.Sites, s => Assert.False(s.Money.HasSales));
        Assert.DoesNotContain(vm.CardLines, l => l.Label.Contains("Vendas", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_site_that_sells_has_its_account_and_the_others_stay_without_one()
    {
        var h = new Harness();
        var query = new FakeQuery<SitesOverview>(new SitesOverview(null, null, [Site("loja", "Loja"), Site("curso", "Curso"), Site("blog", "Blog")]));
        var vm = new SitesViewModel(query, new FakeSales(FakeSales.Of("loja", 1_000m, 100m, 40m, 9), FakeSales.Of("curso", 500m, 0, 20m, 2)), h.Context);
        await vm.RefreshAsync();

        SiteMoney loja = vm.Sites[0].Money;
        Assert.Equal("R$ 860,00", loja.NetText);
        Assert.Equal(
            [("Faturamento", "R$ 1.000,00"), ("Devoluções e ajustes", "-R$ 100,00"), ("Taxas da Stripe", "-R$ 40,00"), ("Lucro líquido", "R$ 860,00"), ("Pagamentos", "9"), ("Líquido em 12 meses", "R$ 860,00")],
            loja.Lines.Select(l => (l.Label, l.Value)));
        Assert.Equal([0d, 860d], loja.Chart.Series[0].Values);
        Assert.DoesNotContain(vm.Sites[1].Money.Lines, l => l.Label == "Devoluções e ajustes");
        Assert.False(vm.Sites[2].Money.HasSales);
        Assert.Equal(string.Empty, vm.Sites[2].Money.NetText);

        Assert.Equal("R$ 1.340,00", vm.Money.NetText);
        Assert.Equal([0d, 1_340d], vm.Money.Chart.Series[0].Values);
        Assert.Contains(vm.CardLines, l => l == new CardLine("Vendas, líquido em 30 dias", "R$ 1.340,00"));

        await h.Display.SetAsync(true);
        Assert.Equal(PtBr.Mask, vm.Money.NetText);
        Assert.All(vm.Sites[0].Money.Lines, l => Assert.Equal(PtBr.Mask, l.Value));
    }

    [Fact]
    public async Task Currencies_are_never_added_together()
    {
        var query = new FakeQuery<SitesOverview>(new SitesOverview(null, null, [Site("loja", "Loja")]));
        var vm = new SitesViewModel(query, new FakeSales(FakeSales.Of("loja", 10m, 0, 0, 1, "USD"), FakeSales.Of("loja", 100m, 0, 0, 5)), new Harness().Context);
        await vm.RefreshAsync();

        Assert.Equal("R$ 100,00 e US$ 10,00", vm.Money.NetText);
        Assert.Equal([0d, 100d], vm.Money.Chart.Series[0].Values);
    }

    [Fact]
    public async Task The_sales_do_not_change_the_state_of_the_sites_and_a_new_read_shows_at_once()
    {
        var h = new Harness();
        var sales = new FakeSales();
        var vm = new SitesViewModel(new FakeQuery<SitesOverview>(new SitesOverview(null, null, [Site("loja", "Loja")])), sales, h.Context);
        h.Control.Raise(new SourceStatus(SourceIds.SitesUptime, SourceState.Ok, h.Time.GetUtcNow(), null, null, null, 0));
        h.Control.Raise(new SourceStatus(SourceIds.SitesSales, SourceState.Error, null, null, CollectorErrorKind.Unauthorized, "A Stripe recusou a chave.", 1));

        Assert.Equal(AreaStatusKind.Ok, vm.Status.Kind);
        Assert.Equal("A Stripe recusou a chave.", vm.SalesProblem);

        sales.Value = new SalesOverview([FakeSales.Of("loja", 100m, 0, 0, 1)]);
        h.Control.Raise(new SourceStatus(SourceIds.SitesSales, SourceState.Running, null, null, null, null, 0));
        h.Control.Raise(new SourceStatus(SourceIds.SitesSales, SourceState.Ok, h.Time.GetUtcNow(), null, null, null, 0));

        Assert.True(vm.Money.HasSales);
        Assert.Equal(string.Empty, vm.SalesProblem);
    }

    [Fact]
    public async Task A_site_is_its_initials_in_the_narrow_menu()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("a", "Painel de clientes"), Site("b", "portfólio"), Site("c", "B"));

        Assert.Equal(["PC", "PO", "B"], vm.VisibleSites.OrderBy(s => s.Id, StringComparer.Ordinal).Select(s => s.Initials));
    }

    [Fact]
    public async Task The_site_list_puts_problems_first_and_opens_none()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("ok", "Ok"), Site("cert", "Cert", certificateDays: 5), Site("down", "Down", up: false), Site("ok2", "Ok 2"));

        Assert.Equal(["down", "cert", "ok", "ok2"], vm.VisibleSites.Select(s => s.Id));
        Assert.False(vm.HasSelected);
        Assert.Equal(("Sites", "4 sites"), (vm.PageTitle, vm.PageSubtitle));
        Assert.Equal(["fora do ar", "cert. 5 dias", "120 ms", "120 ms"], vm.VisibleSites.Select(s => s.RowNote));
        Assert.Equal([Tone.Bad, Tone.Warning, Tone.Neutral, Tone.Neutral], vm.VisibleSites.Select(s => s.RowNoteTone));
        Assert.Equal([SiteState.Down, Tone.Warning, SiteState.Up, SiteState.Up], vm.VisibleSites.Select(s => s.Mark));
        Assert.Equal([Tone.Neutral, Tone.Bad, Tone.Warning], vm.Filters.Select(f => f.Mark));
        Assert.Equal("ok.example.com", vm.VisibleSites[2].Host);
        Assert.EndsWith("· HTTP 200", vm.VisibleSites[2].LastCheckText, StringComparison.Ordinal);
        Assert.EndsWith("· sem resposta", vm.VisibleSites[0].LastCheckText, StringComparison.Ordinal);
        Assert.Equal([4, 1, 1], vm.Filters.Select(f => f.Count));
    }

    [Fact]
    public async Task Searching_and_filtering_the_sites_ignore_case_and_accents()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("loja", "Loja Açaí"), Site("blog", "Blog", up: false), Site("portal", "Portal", certificateDays: -1));

        vm.SearchText = " ACAI ";
        Assert.Equal(["loja"], vm.VisibleSites.Select(s => s.Id));

        vm.SearchText = "portal.example";
        Assert.Equal(["portal"], vm.VisibleSites.Select(s => s.Id));

        vm.SelectedFilter = vm.Filters.Single(f => f.Filter == SiteFilter.Down);
        Assert.True(vm.HasNoMatch);
        Assert.Null(vm.Selected);

        vm.SearchText = string.Empty;
        Assert.Equal(["blog"], vm.VisibleSites.Select(s => s.Id));

        vm.SelectedFilter = vm.Filters.Single(f => f.Filter == SiteFilter.Certificate);
        Assert.Equal(["portal"], vm.VisibleSites.Select(s => s.Id));
        Assert.Equal("cert. vencido", vm.VisibleSites[0].RowNote);
        Assert.False(vm.HasNoMatch);
    }

    [Fact]
    public async Task The_picked_site_stays_selected_across_reads_and_searches()
    {
        (SitesViewModel vm, FakeQuery<SitesOverview> query) = await SitesPage(Site("a", "A"), Site("b", "B"), Site("c", "C"));
        vm.Selected = vm.VisibleSites[1];

        vm.Selected = null; // the list writes this when its items change
        Assert.Equal("b", vm.Selected?.Id);

        query.Value = new SitesOverview(null, null, [Site("a", "A", up: false), Site("b", "B novo"), Site("c", "C")]);
        await vm.RefreshAsync();
        Assert.Equal("B novo", vm.Selected?.Name);
        Assert.Same(vm.VisibleSites[1], vm.Selected);

        vm.SearchText = "a.example"; // leaves it out
        Assert.Null(vm.Selected);
        vm.SearchText = string.Empty;
        Assert.Equal("b", vm.Selected?.Id);
        Assert.Equal("B novo", vm.PageTitle);
        Assert.StartsWith("b.example.com, checado", vm.PageSubtitle, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_closes_the_open_site_and_names_the_page()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("a", "A"), Site("b", "B", up: false));
        SiteFilterOption down = vm.Filters.Single(f => f.Filter == SiteFilter.Down);
        vm.OpenCommand.Execute(vm.VisibleSites[1]);
        Assert.True(vm.HasSelected);
        Assert.DoesNotContain(vm.Filters, f => f.IsShown);

        vm.ShowFilterCommand.Execute(down);

        Assert.False(vm.HasSelected);
        Assert.True(down.IsShown);
        Assert.Equal((down.Title, "1 site"), (vm.PageTitle, vm.PageSubtitle));
        vm.SearchText = "b";
        Assert.Equal("1 site com “b”", vm.PageSubtitle);
    }

    [Fact]
    public async Task The_visits_of_all_sites_are_added_up_and_the_sites_ranked()
    {
        DailyPoint<long?>[] Days(long before, long after, long today) =>
            [.. Enumerable.Range(0, 15).Select(i => new DailyPoint<long?>($"2026-11-{18 + i:00}".Replace("-11-31", "-12-01", StringComparison.Ordinal).Replace("-11-32", "-12-02", StringComparison.Ordinal), i < 7 ? before : i < 14 ? after : today))];
        (SitesViewModel vm, _) = await SitesPage(
            Site("small", "Small") with { Visits30Days = 50, Visits30DaySeries = Days(10, 10, 500) },
            Site("big", "Big") with { Visits30Days = 200, Visits30DaySeries = Days(10, 20, 0) },
            Site("none", "None") with { Visits30Days = null, Visits30DaySeries = [] });

        Assert.Equal(["big", "small"], vm.Ranking.Select(r => r.Site.Id));
        Assert.Equal([1, 0.25], vm.Ranking.Select(r => r.Share));
        Assert.Equal("250", vm.TotalVisits.TotalText);
        Assert.Equal(("+50% na semana", Tone.Good), (vm.TotalVisits.TrendText, vm.TotalVisits.TrendTone));
        Assert.Equal(500, vm.TotalVisits.Chart.Series[0].Values[^1]);

        SiteBlock big = vm.Sites[1];
        Assert.Equal(("+100% na semana", Tone.Good), (big.Visits.TrendText, big.Visits.TrendTone));
        Assert.Equal("estável na semana", vm.Sites[0].Visits.TrendText);
        Assert.Equal(["qua 02/12", "ter 01/12"], big.Week.Take(2).Select(d => d.DayText));
        Assert.Equal([0, 1], big.Week.Take(2).Select(d => d.Share));
        Assert.Contains(big.Facts, f => f.Label == "Posição em visitas" && f.Value == "1º de 2");
        Assert.Equal(PtBr.Missing, vm.Sites[2].Visits.TotalText);
    }

    [Fact]
    public async Task The_countries_of_all_sites_are_added_up_the_busiest_first()
    {
        (SitesViewModel vm, _) = await SitesPage(
            Site("a", "A") with { Countries = [new("BR", 600), new("T1", 100)], CountriesCountRobots = true },
            Site("b", "B") with { Countries = [new("US", 200), new("BR", 100)] },
            Site("c", "C"));

        Assert.Equal(["Brasil", "Estados Unidos", "Rede Tor"], vm.Origins.Top.Select(c => c.Name));
        Assert.Equal(["700", "200", "100"], vm.Origins.Top.Select(c => c.ValueText));
        Assert.Equal(["70%", "20%", "10%"], vm.Origins.Top.Select(c => c.ShareText));
        Assert.Equal(["Brasil", "Estados Unidos"], vm.Origins.Points.Select(p => p.Name)); // Tor is not a place
        Assert.Null(vm.Origins.Top[2].Point);
        Assert.Equal(("2 países", "1.000", string.Empty), (vm.Origins.CountText, vm.Origins.TotalText, vm.Origins.MoreText));
        Assert.Contains("robôs", vm.Origins.Note);

        Assert.Equal(("1 país", "700"), (vm.Sites[0].Origins.CountText, vm.Sites[0].Origins.TotalText));
        Assert.DoesNotContain("robôs", vm.Sites[1].Origins.Note);
        Assert.False(vm.Sites[2].Origins.HasCountries);
    }

    [Fact]
    public async Task The_countries_card_names_the_first_ones_and_counts_the_rest()
    {
        string[] codes = ["BR", "US", "PT", "AR", "DE", "MX", "FR", "GB", "ES", "JP"];
        (SitesViewModel vm, _) = await SitesPage(Site("a", "A") with { Countries = codes.Select((c, i) => new CountryTraffic(c, 100 - i)).ToList() });

        Assert.Equal(SitesViewModel.RankedCountries, vm.Origins.Top.Count);
        Assert.Equal("e mais 2", vm.Origins.MoreText);
        Assert.Equal(10, vm.Origins.Points.Count);
    }

    [Fact]
    public async Task Without_countries_the_globe_is_not_shown()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("a", "A"));
        Assert.False(vm.Origins.HasCountries);
    }

    [Fact]
    public async Task A_site_shows_its_most_viewed_pages()
    {
        (SitesViewModel vm, _) = await SitesPage(
            Site("a", "A") with { Pages = [new("/", 1200), new("/pre%C3%A7os", 300)] },
            Site("b", "B") with { Pages = Enumerable.Range(0, 20).Select(i => new PageTraffic($"/p{i}", 40 - i)).ToList() },
            Site("c", "C"));

        Assert.Equal([("Página inicial", "1.200", 1.0), ("/preços", "300", 0.25)], vm.Sites[0].Reading.Pages.Select(p => (p.Path, p.ValueText, p.Share)));
        Assert.Equal(SitesViewModel.RankedPages, vm.Sites[1].Reading.Pages.Count);
        Assert.False(vm.Sites[2].Reading.HasAny);
    }

    [Fact]
    public async Task The_origins_of_the_visits_show_once_a_visit_came_from_somewhere()
    {
        (SitesViewModel vm, _) = await SitesPage(
            Site("a", "A") with { Referrers = [new("", 60), new("social.example.com", 30)] },
            Site("b", "B") with { Referrers = [new("", 5)] });

        SiteReading reading = vm.Sites[0].Reading;
        Assert.Equal([("Acesso direto", "60", "67%", 1.0), ("social.example.com", "30", "33%", 0.5)], reading.Referrers.Select(r => (r.Name, r.ValueText, r.ShareText, r.Share)));
        Assert.Equal((false, true), (reading.HasPages, reading.HasAny));
        Assert.False(vm.Sites[1].Reading.HasAny); // only direct visits say nothing
    }

    [Fact]
    public async Task The_sites_summary_adds_up_every_site()
    {
        (SitesViewModel vm, _) = await SitesPage(Site("a", "A"), Site("b", "B", up: false, certificateDays: 3));
        Assert.Equal(["1 de 2", "99%", "20", "140", "3 dias"], vm.Summary.Select(s => s.Value));
        Assert.Equal("1 fora do ar", vm.Summary[0].Caption);
        Assert.Equal(("B", Tone.Warning), (vm.Summary[4].Caption, vm.Summary[4].Tone));

        (SitesViewModel empty, _) = await SitesPage();
        Assert.Empty(empty.Summary);
        Assert.Null(empty.Selected);
        Assert.False(empty.HasNoMatch);
        Assert.True(empty.ShowEmpty);
    }

    [Fact]
    public async Task With_many_sites_the_overview_card_names_the_problems_and_counts_the_rest()
    {
        SiteOverview[] sites = [.. Enumerable.Range(1, 11).Select(i => Site($"s{i}", $"Site {i}")), Site("down", "Fora", up: false)];
        (SitesViewModel vm, _) = await SitesPage(sites);

        Assert.Equal("11 de 12", vm.CardHeadline);
        Assert.Equal(["Fora", "Site 1", "Site 2", "Site 3", "Site 4"], vm.CardLines.Skip(2).Take(SitesViewModel.CardSites).Select(l => l.Label));
        Assert.Equal(new CardLine("Outros sites", "+7"), vm.CardLines[2 + SitesViewModel.CardSites]);
    }

    [Fact]
    public async Task Health_masks_numbers_and_compares_with_the_average()
    {
        var h = new Harness();
        var vm = new HealthViewModel(new FakeQuery<HealthOverview>(Samples.Health()), h.Context);
        await vm.RefreshAsync();

        Assert.Equal("8.432", vm.CardHeadline);
        Assert.Equal("7 h 32 min", vm.LastNightText);
        Assert.Equal("7.000 (+20%)", vm.CardLines[0].Value);
        Assert.Equal("7 h 32 min", vm.Sleep.CardHeadline);
        Assert.Equal("noite de 02/12", vm.Sleep.CardCaption);
        Assert.StartsWith("+", vm.Sleep.CardTrend, StringComparison.Ordinal);

        await h.Display.SetAsync(true);
        Assert.Equal(PtBr.Mask, vm.CardHeadline);
        Assert.Equal(PtBr.Mask, vm.LastNightText);
        Assert.Equal(PtBr.Mask, vm.Sleep.CardHeadline);
        Assert.Equal(PtBr.Mask, vm.Sleep.CardTrend);
        Assert.Empty(vm.Sleep.CardSpark);
        Assert.Equal(PtBr.Mask, vm.Metrics[0].TodayText);
    }

    [Fact]
    public async Task Health_draws_the_distance_in_km_until_another_metric_is_picked()
    {
        var h = new Harness();
        var vm = new HealthViewModel(new FakeQuery<HealthOverview>(Samples.Health()), h.Context);
        await vm.RefreshAsync();

        Assert.Equal(HealthMetric.Distance, vm.SelectedMetric?.Metric);
        Assert.Single(vm.Metrics, m => m.IsSelected);

        vm.SelectMetricCommand.Execute(vm.Metrics.Single(m => m.Metric == HealthMetric.Steps));

        Assert.Equal(HealthMetric.Steps, vm.SelectedMetric?.Metric);
    }

    [Fact]
    public async Task Health_tiles_leave_out_oxygen_and_weight_and_split_in_two_lines()
    {
        var h = new Harness();
        var vm = new HealthViewModel(new FakeQuery<HealthOverview>(Samples.Health()), h.Context);
        await vm.RefreshAsync();

        Assert.DoesNotContain(vm.Tiles, t => t.Metric is HealthMetric.Spo2 or HealthMetric.Weight);
        Assert.Equal(4, vm.TilesTop.Count);
        Assert.Equal([HealthMetric.SleepMinutes, HealthMetric.Distance], vm.TilesBottom.Select(t => t.Metric));
    }

    [Fact]
    public void The_streak_shows_the_weeks_and_each_day_of_this_week()
    {
        var vm = new TrainingViewModel();
        var streak = new TrainingStreak(3,
        [
            new TrainingStreakDay("2026-11-30", "Run", false, false),
            new TrainingStreakDay("2026-12-01", null, false, false),
            new TrainingStreakDay("2026-12-02", "WeightTraining", true, false),
            new TrainingStreakDay("2026-12-03", null, false, true),
            new TrainingStreakDay("2026-12-04", null, false, true),
            new TrainingStreakDay("2026-12-05", null, false, true),
            new TrainingStreakDay("2026-12-06", null, false, true),
        ]);
        var overview = new TrainingOverview(null, [], [], [], [], []) { ActivityCount = 2, Streak = streak };
        var h = new Harness();

        vm.Project(overview, h.Display, "2026-12-02", new AreaStatus(AreaStatusKind.Ok, "atualizado"));

        Assert.True(vm.HasStreak);
        Assert.Equal("3", vm.StreakWeeksText);
        Assert.Equal("semanas", vm.StreakWeeksCaption);
        Assert.Equal(["S", "T", "Q", "Q", "S", "S", "D"], vm.StreakDays.Select(d => d.Letter));
        Assert.Equal(["30", "1", "2", "3", "4", "5", "6"], vm.StreakDays.Select(d => d.DayNumber));
        Assert.Equal([true, false, true, false, false, false, false], vm.StreakDays.Select(d => d.HasActivity));
        Assert.Same(TrainingViewModel.SportIcon("WeightTraining"), vm.StreakDays[2].Icon);
        Assert.NotSame(TrainingViewModel.SportIcon("Run"), TrainingViewModel.SportIcon("Ride"));
    }

    [Fact]
    public async Task Health_asks_to_sign_in_again_but_keeps_showing_the_stored_data()
    {
        var h = new Harness();
        var vm = new HealthViewModel(new FakeQuery<HealthOverview>(Samples.Health()), h.Context);
        await vm.RefreshAsync();
        Assert.False(vm.NeedsSignIn);
        Assert.False(vm.ShowSignInNotice);

        h.Control.Raise(new SourceStatus(SourceIds.Health, SourceState.Error, h.Time.GetUtcNow().AddDays(-1), null, CollectorErrorKind.Unauthorized, "Entre de novo.", 1));

        Assert.True(vm.NeedsSignIn);
        Assert.True(vm.HasData);
        Assert.True(vm.ShowSignInNotice);
        Assert.Equal("Entre de novo.", vm.Status.Text);
        Assert.Equal("8.432", vm.CardHeadline); // the dashboard keeps working with what is stored
        Assert.Contains("Entre de novo", vm.EmptyText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_successful_run_of_its_source_reloads_the_area()
    {
        var h = new Harness();
        var query = new FakeQuery<AiOverview>(Samples.Ai());
        var vm = new AiViewModel(query, h.Context);
        await vm.RefreshAsync();
        int before = query.Calls;

        h.Control.Raise(new SourceStatus(SourceIds.Ai, SourceState.Running, null, null, null, null, 0));
        Assert.Equal(before, query.Calls);
        Assert.Equal("atualizando…", vm.Status.Text);

        h.Control.Raise(new SourceStatus(SourceIds.Ai, SourceState.Ok, h.Time.GetUtcNow(), null, null, null, 0));
        Assert.Equal(before + 1, query.Calls);
        Assert.Equal("atualizado agora", vm.Status.Text);

        h.Control.Raise(new SourceStatus(SourceIds.Finance, SourceState.Ok, h.Time.GetUtcNow(), null, null, null, 0));
        Assert.Equal(before + 1, query.Calls);
    }

    [Fact]
    public async Task The_status_text_ages_with_the_clock()
    {
        var h = new Harness();
        var vm = new AiViewModel(new FakeQuery<AiOverview>(Samples.Ai()), h.Context);
        h.Control.Raise(new SourceStatus(SourceIds.Ai, SourceState.Ok, h.Time.GetUtcNow(), null, null, null, 0));

        h.Time.Advance(TimeSpan.FromMinutes(5));
        await vm.RefreshAsync();

        Assert.Equal("atualizado há 5 min", vm.Status.Text);
    }

    [Fact]
    public async Task A_failing_query_shows_a_generic_message_and_reports_an_unreachable_database()
    {
        var h = new Harness();
        var query = new FakeQuery<AiOverview>(Samples.Ai()) { Failure = new TimeoutException("mongodb://" + "user:secret" + "@host") };
        var vm = new AiViewModel(query, h.Context);
        int unreachable = 0;
        vm.DatabaseUnreachable += (_, _) => unreachable++;

        await vm.RefreshAsync();

        Assert.Equal("Não foi possível consultar o banco.", vm.LoadError);
        Assert.DoesNotContain("secret", vm.LoadError);
        Assert.Equal(1, unreachable);
        Assert.True(vm.IsLoaded);

        query.Failure = new InvalidOperationException("detalhe com dado");
        await vm.RefreshAsync();
        Assert.Equal("Não foi possível ler os dados.", vm.LoadError);
        Assert.Equal(1, unreachable);
    }

    [Fact]
    public async Task Refresh_now_asks_the_scheduler_for_each_source_of_the_area()
    {
        var h = new Harness();
        var vm = new SitesViewModel(new FakeQuery<SitesOverview>(Samples.Sites()), new FakeSales(), h.Context);

        await vm.RefreshNowCommand.ExecuteAsync(null);

        Assert.Equal([SourceIds.SitesAnalytics, SourceIds.SitesUptime, SourceIds.SitesSales], h.Control.Refreshed);
    }
}
