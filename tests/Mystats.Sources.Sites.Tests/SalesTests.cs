using System.Net;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Data.Documents;
using Mystats.Sources.Sites.Sales;
using Mystats.Sources.Sites.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Mystats.Sources.Sites.Tests;

public sealed class SalesTests
{
    // 2026-12-10 12:00 in a zone three hours behind UTC, like Brazil.
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeStripe _stripe = new();
    private readonly FakeSiteSalesRepository _sales = new();
    private readonly SiteKeyStore _keys = new(new InMemorySecretVault());
    private readonly FakeTimeProvider _time = new(Now);

    public SalesTests() => _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(-3), "test", "test"));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StripeClient Client(HttpMessageHandler? handler = null) =>
        new(new HttpClient(handler ?? _stripe) { BaseAddress = StripeClient.BaseAddress }, _time);

    private Task<int> CollectAsync(HttpMessageHandler? handler = null, params string[] sites)
    {
        var settings = new MystatsSettings
        {
            Sites = (sites.Length > 0 ? sites : ["loja"]).Select(id => new SiteSettings { Id = id, Name = id, Url = $"https://{id}.example.com" }).ToList(),
        };
        return new SalesCollector(Client(handler), _keys, _sales)
            .CollectAsync(new CollectionContext(settings, _time, _time.GetUtcNow(), CollectionTrigger.Scheduled), Ct);
    }

    private static DateTimeOffset At(int day, int hour = 12) => new(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(-3));

    private SiteSalesAmount Amount(string site, string day) => Assert.Single(_sales.Stored[(site, day)].Amounts);

    [Fact]
    public async Task Without_a_key_there_is_nothing_to_configure_or_to_ask()
    {
        CollectorException ex = await Assert.ThrowsAsync<CollectorException>(() => CollectAsync());

        Assert.Equal(CollectorErrorKind.NotConfigured, ex.Kind);
        Assert.Empty(_stripe.Requests);
        Assert.Empty(_sales.Stored);
    }

    [Fact]
    public async Task A_day_has_what_was_paid_the_refunds_the_fees_and_what_was_left()
    {
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Accounts[FakeStripe.Key].AddRange(
        [
            new Movement("charge", 10_000, 438, At(9)),
            new Movement("charge", 4_990, 238, At(9, 18)),
            new Movement("refund", -4_990, 0, At(9, 20)),
            new Movement("fee", -200, 0, At(9, 21)),
            // Money that only changes place.
            new Movement("payout", -9_000, 0, At(9, 22)),
            new Movement("topup", 50_000, 0, At(9, 22)),
            new Movement("risk_reserved_funds", -1_000, 0, At(9, 22)),
            new Movement("something_new", -7_777, 0, At(9, 22)),
        ]);

        int written = await CollectAsync();

        Assert.Equal(SalesCollector.FirstRunDays, written);
        Assert.Equal(new SiteSalesAmount { Currency = "BRL", Gross = 149.90m, Refunds = 49.90m, Fees = 8.76m, Net = 91.24m, Count = 2 }, Amount("loja", "2026-12-09"));
        Assert.Empty(_sales.Stored[("loja", "2026-12-10")].Amounts);
    }

    [Fact]
    public async Task A_dispute_and_a_payment_that_failed_later_take_the_money_back()
    {
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Accounts[FakeStripe.Key].AddRange(
        [
            new Movement("charge", 5_000, 200, At(8)),
            new Movement("charge_failure", -5_000, -200, At(8, 15)),
            new Movement("dispute", -3_000, 5_500, At(9)),
            new Movement("dispute_reversal", 3_000, -5_500, At(10, 9)),
        ]);

        await CollectAsync();

        Assert.Equal(new SiteSalesAmount { Currency = "BRL" }, Amount("loja", "2026-12-08"));
        Assert.Equal((30m, 55m, -85m, 0), (Amount("loja", "2026-12-09").Refunds, Amount("loja", "2026-12-09").Fees, Amount("loja", "2026-12-09").Net, Amount("loja", "2026-12-09").Count));
        Assert.Equal((-30m, -55m, 85m), (Amount("loja", "2026-12-10").Refunds, Amount("loja", "2026-12-10").Fees, Amount("loja", "2026-12-10").Net));
    }

    [Fact]
    public async Task A_sale_belongs_to_its_local_day()
    {
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Accounts[FakeStripe.Key].AddRange([new Movement("charge", 1_000, 0, At(7, 23)), new Movement("charge", 2_000, 0, At(8, 0))]); // both on the 8th in UTC

        await CollectAsync();

        Assert.Equal(10m, Amount("loja", "2026-12-07").Gross);
        Assert.Equal(20m, Amount("loja", "2026-12-08").Gross);
    }

    [Theory]
    [InlineData("brl", 1234, 12.34)]
    [InlineData("usd", 1234, 12.34)]
    [InlineData("jpy", 1234, 1234)]
    [InlineData("isk", 500, 5)]
    [InlineData("ugx", 500, 5)]
    [InlineData("kwd", 5120, 5.12)]
    public void The_smallest_unit_depends_on_the_currency(string currency, long amount, double expected)
    {
        SiteSalesAmount closed = Assert.Single(SalesBook.Close([new StripeTransaction { Id = "txn_1", Amount = amount, Currency = currency, Category = "charge" }]));

        Assert.Equal((currency.ToUpperInvariant(), (decimal)expected), (closed.Currency, closed.Net));
    }

    [Fact]
    public async Task The_first_read_takes_a_year_and_the_next_ones_only_the_last_days()
    {
        _keys.Set("loja", FakeStripe.Key);
        await CollectAsync();
        Assert.Equal(12, _stripe.Requests.Count); // 365 days in windows of 31
        Assert.Equal(12, _sales.Upserts);
        Assert.Contains(("loja", "2025-12-11"), _sales.Stored.Keys);

        _stripe.Requests.Clear();
        _time.Advance(TimeSpan.FromDays(4));
        _stripe.Accounts[FakeStripe.Key].Add(new Movement("charge", 1_000, 0, At(12)));
        int written = await CollectAsync();

        Assert.Equal(7, written); // the 8th to the 14th
        Assert.Single(_stripe.Requests);
        Assert.Equal(10m, Amount("loja", "2026-12-12").Gross);
    }

    [Fact]
    public async Task Another_account_in_the_same_site_is_read_from_the_start()
    {
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Accounts[FakeStripe.Key].Add(new Movement("charge", 1_000, 0, At(1)));
        await CollectAsync();

        _keys.Set("loja", FakeStripe.OtherKey);
        _stripe.Accounts[FakeStripe.OtherKey].Add(new Movement("charge", 7_000, 0, At(2)));
        await CollectAsync();

        Assert.Empty(_sales.Stored[("loja", "2026-12-01")].Amounts);
        Assert.Equal(70m, Amount("loja", "2026-12-02").Gross);
        Assert.All(_sales.Stored.Values, d => Assert.DoesNotContain(d.KeyMark, FakeStripe.OtherKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Every_page_is_read()
    {
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Accounts[FakeStripe.Key].AddRange(Enumerable.Range(0, 250).Select(i => new Movement("charge", 100, 0, At(5).AddSeconds(i))));

        await CollectAsync();

        Assert.Equal((250m, 250), (Amount("loja", "2026-12-05").Gross, Amount("loja", "2026-12-05").Count));
        Assert.Equal(2, _stripe.Requests.Count(r => r.Query.ContainsKey("starting_after")));
    }

    [Fact]
    public async Task Each_site_is_read_with_its_own_key_and_nothing_is_written_to_stripe()
    {
        _keys.Set("loja", FakeStripe.Key);
        _keys.Set("curso", FakeStripe.OtherKey);
        _stripe.Accounts[FakeStripe.Key].Add(new Movement("charge", 1_000, 0, At(9)));
        _stripe.Accounts[FakeStripe.OtherKey].Add(new Movement("charge", 2_000, 0, At(9)));

        await CollectAsync(null, "loja", "curso", "blog");

        Assert.Equal((10m, 20m), (Amount("loja", "2026-12-09").Gross, Amount("curso", "2026-12-09").Gross));
        Assert.DoesNotContain(_sales.Stored.Keys, k => k.Site == "blog");
        Assert.All(_stripe.Requests, r =>
        {
            Assert.Equal((HttpMethod.Get, "https://api.stripe.com/v1/balance_transactions"), (r.Method, r.Address.GetLeftPart(UriPartial.Path)));
            Assert.DoesNotContain("rk_live", r.Address.Query, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, CollectorErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, CollectorErrorKind.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, CollectorErrorKind.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, CollectorErrorKind.ProviderError)]
    [InlineData(HttpStatusCode.Redirect, CollectorErrorKind.ProviderError)]
    public async Task A_refusal_of_one_site_does_not_stop_the_others_and_its_message_names_nothing(HttpStatusCode status, CollectorErrorKind kind)
    {
        _keys.Set("curso", FakeStripe.OtherKey);
        _keys.Set("loja", FakeStripe.Key);
        _stripe.Failures[FakeStripe.OtherKey] = () => FakeStripe.Refusal(status);
        _stripe.Accounts[FakeStripe.Key].Add(new Movement("charge", 1_000, 0, At(9)));

        CollectorException ex = await Assert.ThrowsAsync<CollectorException>(() => CollectAsync(null, "curso", "loja"));

        Assert.Equal(kind, ex.Kind);
        Assert.Equal(10m, Amount("loja", "2026-12-09").Gross);
        Assert.All(["rk_live", "curso", "http", "names the key"], text => Assert.DoesNotContain(text, ex.Message, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_network_failure_and_an_unreadable_answer_have_safe_messages()
    {
        _keys.Set("loja", FakeStripe.Key);
        CollectorException network = await Assert.ThrowsAsync<CollectorException>(
            () => CollectAsync(new ThrowingHandler(_ => new HttpRequestException("api.stripe.com refused"))));
        Assert.Equal((CollectorErrorKind.Network, "Não foi possível falar com a Stripe."), (network.Kind, network.Message));

        _stripe.Failures[FakeStripe.Key] = () => FakeCloudflareHandler.Json("<html>");
        CollectorException odd = await Assert.ThrowsAsync<CollectorException>(() => CollectAsync());
        Assert.Equal((CollectorErrorKind.ProviderError, "A Stripe devolveu uma resposta inesperada."), (odd.Kind, odd.Message));

        // "There is more" without a movement to go on from must not ask forever.
        _stripe.Failures[FakeStripe.Key] = () => FakeCloudflareHandler.Json("""{"data":[],"has_more":true}""");
        odd = await Assert.ThrowsAsync<CollectorException>(() => CollectAsync());
        Assert.Equal(CollectorErrorKind.ProviderError, odd.Kind);
    }

    [Theory]
    [InlineData("sk_live_fake_1", "movimentar dinheiro")]
    [InlineData("rk_test_fake_1", "modo de teste")]
    [InlineData("pk_live_fake_1", "rk_live_")]
    [InlineData("rk_live_fa ke", "chave inteira")]
    public async Task Only_a_restricted_live_key_is_accepted_and_the_others_never_reach_stripe(string key, string said)
    {
        string? problem = await new SalesKeyCheck(Client()).ProblemAsync(key, Ct);

        Assert.Contains(said, problem, StringComparison.Ordinal);
        Assert.Empty(_stripe.Requests);
    }

    [Fact]
    public async Task A_new_key_is_tried_and_only_a_refusal_stops_it()
    {
        var check = new SalesKeyCheck(Client());
        Assert.Null(await check.ProblemAsync(FakeStripe.Key, Ct));

        _stripe.Failures[FakeStripe.Key] = () => FakeStripe.Refusal(HttpStatusCode.Forbidden);
        Assert.Contains("Balance", await check.ProblemAsync(FakeStripe.Key, Ct), StringComparison.Ordinal);

        Assert.Null(await new SalesKeyCheck(Client(new ThrowingHandler(_ => new HttpRequestException()))).ProblemAsync(FakeStripe.Key, Ct));
    }
}
