using System.Net;
using System.Text.Json;
using Mystats.Core.Config;
using Mystats.Core.Payments;
using Mystats.Sources.Finance.Asaas;
using Mystats.Sources.Finance.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Mystats.Sources.Finance.Tests;

/// <summary>The Asaas client over a fake handler. No test calls Asaas, and the codes and keys here are made up.</summary>
public sealed class AsaasTests
{
    private const string RealKey = "$aact_prod_exemplo::$aach_0000";
    private const string TestKey = "$aact_hmlg_exemplo::$aach_0000";
    private const string Reference = "a1b2c3d4e5f6";

    private static readonly PaymentCode Pix = new(PaymentMethod.Pix, "codigo-pix-de-exemplo");
    private static readonly PaymentCode Boleto = new(PaymentMethod.Boleto, "03399777792990000000004751101017181510000002990");

    private readonly AsaasHandler _http = new();
    private readonly MemoryKeyStore _keys = new() { Value = RealKey };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AsaasPayer Payer() => new(new AsaasClient(new HttpClient(_http)), _keys,
        new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero)));

    private static JsonElement Body(AsaasRequest request) => JsonDocument.Parse(request.Body).RootElement;

    [Theory]
    [InlineData(RealKey, PayerAccount.Real, "https://api.asaas.com/v3/finance/balance")]
    [InlineData(TestKey, PayerAccount.Test, "https://api-sandbox.asaas.com/v3/finance/balance")]
    public async Task The_key_chooses_the_environment_and_goes_only_in_its_header(string key, PayerAccount account, string url)
    {
        _keys.Value = key;
        _http.Answer = _ => AsaasHandler.Json("""{"balance": 5210.96}""");
        AsaasPayer payer = Payer();

        Assert.Equal(5210.96m, await payer.BalanceAsync(Ct));

        Assert.Equal(account, payer.Account);
        AsaasRequest request = Assert.Single(_http.Requests);
        Assert.Equal((HttpMethod.Get, url, key), (request.Method, request.Url, request.Key));
        Assert.Equal("Mystats/1.0", request.UserAgent);
        Assert.Empty(request.Body);
    }

    [Fact]
    public async Task Without_an_asaas_key_nothing_leaves_the_pc()
    {
        _keys.Value = null;
        await Assert.ThrowsAsync<PaymentException>(() => Payer().BalanceAsync(Ct));
        _keys.Value = "rk_live_outra_coisa";
        Assert.Equal(PayerAccount.None, Payer().Account);
        await Assert.ThrowsAsync<PaymentException>(() => Payer().BalanceAsync(Ct));

        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task A_pix_code_says_who_receives_and_the_total_of_today()
    {
        _http.Answer = _ => AsaasHandler.Json("""
            {"value": 400, "totalValue": 412.5, "canBePaid": true,
             "receiver": {"name": "BANCO EXEMPLO S.A.", "tradingName": "Exemplo", "cpfCnpj": "00.000.000/0001-00", "ispbName": "Banco Exemplo"}}
            """);

        PaymentQuote quote = await Payer().QuoteAsync(Pix, Ct);

        Assert.Equal(new PaymentQuote(Pix, "BANCO EXEMPLO S.A.", "00.000.000/0001-00", "Banco Exemplo", 412.5m, null, null, null, null), quote);
        AsaasRequest request = Assert.Single(_http.Requests);
        Assert.Equal((HttpMethod.Post, "https://api.asaas.com/v3/pix/qrCodes/decode"), (request.Method, request.Url));
        Assert.Equal(("codigo-pix-de-exemplo", "2026-12-02"),
            (Body(request).GetProperty("payload").GetString(), Body(request).GetProperty("expectedPaymentDate").GetString()));
    }

    [Theory]
    [InlineData("""{"value": 10, "canBePaid": false, "cannotBePaidReason": "QR Code\n vencido"}""", "Este código não pode ser pago: QR Code vencido")]
    [InlineData("""{"value": 10, "canBePaid": false}""", "Este código não pode ser pago.")]
    [InlineData("""{"value": 10, "canBePaid": true, "finality": "WITHDRAWAL"}""", "Este Pix é de saque ou troco, não de uma fatura.")]
    public async Task A_pix_code_that_cannot_be_paid_says_why(string json, string problem)
    {
        _http.Answer = _ => AsaasHandler.Json(json);

        Assert.Equal(problem, (await Payer().QuoteAsync(Pix, Ct)).Problem);
    }

    [Fact]
    public async Task A_boleto_says_the_fee_and_a_later_day()
    {
        _http.Answer = _ => AsaasHandler.Json("""
            {"minimumScheduleDate": "2026-12-03", "fee": 1.99,
             "bankSlipInfo": {"value": 0, "beneficiaryName": "BANCO EXEMPLO S.A.", "beneficiaryCpfCnpj": "00.000.000/0001-00", "totalPaidValue": 0}}
            """);

        PaymentQuote quote = await Payer().QuoteAsync(Boleto, Ct);

        Assert.Equal(new PaymentQuote(Boleto, "BANCO EXEMPLO S.A.", "00.000.000/0001-00", null, null, 1.99m, "2026-12-03", null, null), quote);
        Assert.Equal("https://api.asaas.com/v3/bill/simulate", Assert.Single(_http.Requests).Url);
    }

    [Fact]
    public async Task Paying_a_pix_sends_the_confirmed_amount_and_the_reference_once()
    {
        _http.Answer = _ => AsaasHandler.Json("""{"id": "pix-1", "status": "AWAITING_REQUEST", "value": 412.5}""");

        PaymentUpdate update = await Payer().PayAsync(new PaymentOrder(Pix, 412.50m, false, Reference), Ct);

        Assert.Equal(new PaymentUpdate("pix-1", PaymentState.Processing, 412.5m, null), update);
        AsaasRequest request = Assert.Single(_http.Requests);
        Assert.Equal((HttpMethod.Post, "https://api.asaas.com/v3/pix/qrCodes/pay"), (request.Method, request.Url));
        JsonElement body = Body(request);
        Assert.Equal(("codigo-pix-de-exemplo", 412.50m), (body.GetProperty("qrCode").GetProperty("payload").GetString(), body.GetProperty("value").GetDecimal()));
        Assert.EndsWith(Reference, body.GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Paying_a_boleto_sends_the_value_only_when_it_is_open(bool isOpen)
    {
        _http.Answer = _ => AsaasHandler.Json("""{"id": "bill-1", "status": "PENDING", "value": 412.5}""");

        await Payer().PayAsync(new PaymentOrder(Boleto, 412.50m, isOpen, Reference), Ct);

        AsaasRequest request = Assert.Single(_http.Requests);
        Assert.Equal("https://api.asaas.com/v3/bill", request.Url);
        Assert.Equal((Boleto.Text, Reference), (Body(request).GetProperty("identificationField").GetString(), Body(request).GetProperty("externalReference").GetString()));
        Assert.Equal(isOpen, Body(request).TryGetProperty("value", out _));
        Assert.False(Body(request).TryGetProperty("scheduleDate", out _));
    }

    [Theory]
    [InlineData("DONE", PaymentState.Paid)]
    [InlineData("REFUSED", PaymentState.Failed)]
    [InlineData("CANCELLED", PaymentState.Cancelled)]
    [InlineData("AWAITING_CRITICAL_ACTION_AUTHORIZATION", PaymentState.NeedsApproval)]
    [InlineData("AWAITING_BALANCE_VALIDATION", PaymentState.Processing)]
    [InlineData("SOMETHING_NEW", PaymentState.Processing)]
    public async Task Each_state_of_a_pix_has_a_meaning(string status, PaymentState state)
    {
        _http.Answer = _ => AsaasHandler.Json($$"""{"id": "pix-1", "status": "{{status}}", "refusalReason": "Motivo"}""");

        Assert.Equal(new PaymentUpdate("pix-1", state, null, "Motivo"), await Payer().StateAsync(PaymentMethod.Pix, "pix-1", Ct));
        Assert.Equal("https://api.asaas.com/v3/pix/transactions/pix-1", _http.Requests[0].Url);
    }

    [Theory]
    [InlineData("PAID", PaymentState.Paid)]
    [InlineData("FAILED", PaymentState.Failed)]
    [InlineData("CANCELLED", PaymentState.Cancelled)]
    [InlineData("REFUNDED", PaymentState.Refunded)]
    [InlineData("BANK_PROCESSING", PaymentState.Processing)]
    [InlineData("AWAITING_CHECKOUT_RISK_ANALYSIS_REQUEST", PaymentState.Processing)]
    public async Task Each_state_of_a_boleto_has_a_meaning(string status, PaymentState state)
    {
        _http.Answer = _ => AsaasHandler.Json($$"""{"id": "bill-1", "status": "{{status}}", "failReasons": ["Motivo"]}""");

        Assert.Equal(new PaymentUpdate("bill-1", state, null, "Motivo"), await Payer().StateAsync(PaymentMethod.Boleto, "bill-1", Ct));
        Assert.Equal("https://api.asaas.com/v3/bill/bill-1", _http.Requests[0].Url);
    }

    [Fact]
    public async Task A_payment_without_an_answer_is_found_by_its_reference()
    {
        _http.Answer = r => AsaasHandler.Json(r.Url.Contains("/pix/", StringComparison.Ordinal)
            ? $$"""{"data": [{"id": "pix-0", "status": "DONE"}, {"id": "pix-1", "status": "DONE", "description": "Fatura do cartão {{Reference}}"}]}"""
            : $$"""{"data": [{"id": "bill-0", "status": "PAID"}, {"id": "bill-1", "status": "PENDING", "externalReference": "{{Reference}}"}]}""");

        Assert.Equal("pix-1", (await Payer().FindAsync(PaymentMethod.Pix, Reference, Ct))!.ProviderId);
        Assert.Equal("bill-1", (await Payer().FindAsync(PaymentMethod.Boleto, Reference, Ct))!.ProviderId);
        Assert.Null(await Payer().FindAsync(PaymentMethod.Pix, "000000000000", Ct));
        Assert.All(_http.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, PaymentProblem.Refused, "O Asaas recusou: Saldo insuficiente")]
    [InlineData(HttpStatusCode.Unauthorized, PaymentProblem.KeyRefused, "O Asaas recusou a chave")]
    [InlineData(HttpStatusCode.Forbidden, PaymentProblem.KeyRefused, "permissões da chave")]
    [InlineData(HttpStatusCode.TooManyRequests, PaymentProblem.Unavailable, "pediu para esperar")]
    [InlineData(HttpStatusCode.TemporaryRedirect, PaymentProblem.Refused, "O Asaas recusou")]
    [InlineData(HttpStatusCode.InternalServerError, PaymentProblem.Uncertain, "não respondeu se pagou")]
    [InlineData(HttpStatusCode.GatewayTimeout, PaymentProblem.Uncertain, "não respondeu se pagou")]
    [InlineData(HttpStatusCode.Conflict, PaymentProblem.Uncertain, "não respondeu se pagou")]
    [InlineData(HttpStatusCode.RequestTimeout, PaymentProblem.Uncertain, "não respondeu se pagou")]
    public async Task A_refused_payment_is_told_from_one_that_may_have_gone(HttpStatusCode status, PaymentProblem problem, string message)
    {
        _http.Answer = _ => AsaasHandler.Json("""{"errors": [{"code": "x", "description": "Saldo insuficiente"}]}""", status);

        PaymentException ex = await Assert.ThrowsAsync<PaymentException>(() => Payer().PayAsync(new PaymentOrder(Pix, 1m, false, Reference), Ct));

        Assert.Equal(problem, ex.Problem);
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
        Assert.Single(_http.Requests);
    }

    public static TheoryData<Exception, PaymentProblem> Failures => new()
    {
        { new HttpRequestException(HttpRequestError.NameResolutionError), PaymentProblem.Unavailable },
        { new HttpRequestException(HttpRequestError.ConnectionError), PaymentProblem.Unavailable },
        { new HttpRequestException(HttpRequestError.ResponseEnded), PaymentProblem.Uncertain },
        { new TaskCanceledException(), PaymentProblem.Uncertain },
        { new IOException(), PaymentProblem.Uncertain },
    };

    [Theory]
    [MemberData(nameof(Failures), DisableDiscoveryEnumeration = true)]
    public async Task Only_a_connection_that_was_never_made_means_nothing_was_sent(Exception failure, PaymentProblem problem)
    {
        _http.Answer = _ => throw failure;

        PaymentException ex = await Assert.ThrowsAsync<PaymentException>(() => Payer().PayAsync(new PaymentOrder(Pix, 1m, false, Reference), Ct));
        Assert.Equal(problem, ex.Problem);

        ex = await Assert.ThrowsAsync<PaymentException>(() => Payer().BalanceAsync(Ct));
        Assert.Equal(PaymentProblem.Unavailable, ex.Problem);
    }

    [Theory]
    [InlineData("<html>")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task A_payment_answered_with_something_else_is_uncertain(string body)
    {
        _http.Answer = _ => AsaasHandler.Json(body);

        PaymentException ex = await Assert.ThrowsAsync<PaymentException>(() => Payer().PayAsync(new PaymentOrder(Boleto, 1m, false, Reference), Ct));

        Assert.True(ex.IsUncertain);
    }

    [Fact]
    public async Task A_new_key_is_tried_before_it_is_stored()
    {
        var check = new AsaasKeyCheck(new AsaasClient(new HttpClient(_http)));
        foreach (string wrong in new[] { "", "rk_live_x", "$aact_prod_com espaço", "$aact_outra_x" })
        {
            Assert.Contains("$aact_prod_", await check.ProblemAsync(wrong, Ct), StringComparison.Ordinal);
        }

        Assert.Empty(_http.Requests);
        _http.Answer = _ => AsaasHandler.Json("""{"balance": 0}""");
        Assert.Null(await check.ProblemAsync(TestKey, Ct));
        _http.Answer = _ => AsaasHandler.Json("{}", HttpStatusCode.Unauthorized);
        Assert.Contains("recusou a chave", await check.ProblemAsync(RealKey, Ct), StringComparison.Ordinal);

        // Without internet it is stored: the wallet says later what is wrong with it.
        _http.Answer = _ => throw new HttpRequestException(HttpRequestError.ConnectionError);
        Assert.Null(await check.ProblemAsync(RealKey, Ct));
    }

    [Fact]
    public void Only_the_app_registers_it_and_it_follows_no_redirect()
    {
        var services = new ServiceCollection();
        services.AddMystatsFinanceSource();
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IBillPayer));

        services.AddMystatsPayments();
        using ServiceProvider provider = services.BuildServiceProvider();
        HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(AsaasClient));
        while (handler is DelegatingHandler delegating)
        {
            handler = delegating.InnerHandler!;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    private sealed record AsaasRequest(HttpMethod Method, string Url, string? Key, string? UserAgent, string Body);

    private sealed class AsaasHandler : HttpMessageHandler
    {
        public List<AsaasRequest> Requests { get; } = [];

        public Func<AsaasRequest, HttpResponseMessage> Answer { get; set; } = _ => Json("{}", HttpStatusCode.NotFound);

        public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) => FakePluggyHandler.Json(json, status);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var seen = new AsaasRequest(
                request.Method,
                request.RequestUri!.GetLeftPart(UriPartial.Path),
                request.Headers.TryGetValues("access_token", out IEnumerable<string>? key) ? key.Single() : null,
                request.Headers.TryGetValues("User-Agent", out IEnumerable<string>? agent) ? agent.Single() : null,
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            Requests.Add(seen);
            return Answer(seen);
        }
    }

    private sealed class MemoryKeyStore : IPaymentKeyStore
    {
        public string? Value { get; set; }

        public event EventHandler? Changed;

        public SecretValue? Get() => Value is null ? null : new SecretValue(Value);

        public void Set(string value)
        {
            Value = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Delete()
        {
            Value = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
