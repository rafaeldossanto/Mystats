using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Mystats.Core.Config;
using Mystats.Core.Payments;

namespace Mystats.Sources.Finance.Asaas;

/// <summary>
/// The few operations of the Asaas API that paying a card bill needs (https://docs.asaas.com): the balance, looking at a code,
/// paying it and reading a payment back. The environment comes from the key: a test key only ever goes to the test address.
/// <para>
/// A failure is a <see cref="PaymentException"/> for the screen. This class does not log, never retries, and tells a payment that
/// was refused from one that may have gone through: anything but a clear refusal after the order left is uncertain.
/// </para>
/// </summary>
internal sealed partial class AsaasClient(HttpClient http)
{
    /// <summary>The address for real money.</summary>
    public static readonly Uri RealAddress = new("https://api.asaas.com/v3/");

    /// <summary>The address of the test environment.</summary>
    public static readonly Uri TestAddress = new("https://api-sandbox.asaas.com/v3/");

    /// <summary>The per-request timeout the DI registration sets on the <see cref="HttpClient"/>. Paying can be slow.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How a real key starts.</summary>
    public const string RealPrefix = "$aact_prod_";

    /// <summary>How a key of the test environment starts.</summary>
    public const string TestPrefix = "$aact_hmlg_";

    private const int MaxReason = 200;

    /// <summary>Which account a key belongs to, or <see cref="PayerAccount.None"/> when it is not an Asaas key.</summary>
    public static PayerAccount AccountOf(SecretValue? key) => key?.Reveal() switch
    {
        { } text when text.StartsWith(RealPrefix, StringComparison.Ordinal) => PayerAccount.Real,
        { } text when text.StartsWith(TestPrefix, StringComparison.Ordinal) => PayerAccount.Test,
        _ => PayerAccount.None,
    };

    /// <summary>The balance of the account.</summary>
    public async Task<decimal> GetBalanceAsync(SecretValue key, CancellationToken cancellationToken) =>
        (await SendAsync<BalanceDto>(key, HttpMethod.Get, "finance/balance", null, false, cancellationToken).ConfigureAwait(false)).Balance
        ?? throw Unexpected(false);

    /// <summary>What a Pix code asks for, on a day.</summary>
    public Task<PixQuoteDto> DecodePixAsync(SecretValue key, string payload, string day, CancellationToken cancellationToken) =>
        SendAsync<PixQuoteDto>(key, HttpMethod.Post, "pix/qrCodes/decode", new { payload, expectedPaymentDate = day }, false, cancellationToken);

    /// <summary>Pays a Pix code.</summary>
    public Task<PixDto> PayPixAsync(SecretValue key, string payload, decimal value, string description, CancellationToken cancellationToken) =>
        SendAsync<PixDto>(key, HttpMethod.Post, "pix/qrCodes/pay", new { qrCode = new { payload }, value, description }, true, cancellationToken);

    /// <summary>A Pix payment.</summary>
    public Task<PixDto> GetPixAsync(SecretValue key, string id, CancellationToken cancellationToken) =>
        SendAsync<PixDto>(key, HttpMethod.Get, "pix/transactions/" + Uri.EscapeDataString(id), null, false, cancellationToken);

    /// <summary>The latest Pix payments made.</summary>
    public async Task<IReadOnlyList<PixDto>> ListPixAsync(SecretValue key, CancellationToken cancellationToken) =>
        (await SendAsync<ListDto<PixDto>>(key, HttpMethod.Get, "pix/transactions?type=DEBIT&limit=100", null, false, cancellationToken).ConfigureAwait(false)).Data
        ?? throw Unexpected(false);

    /// <summary>What a boleto asks for.</summary>
    public Task<BillQuoteDto> SimulateBillAsync(SecretValue key, string line, CancellationToken cancellationToken) =>
        SendAsync<BillQuoteDto>(key, HttpMethod.Post, "bill/simulate", new { identificationField = line }, false, cancellationToken);

    /// <summary>Pays a boleto. The value goes only when the boleto leaves it open.</summary>
    public Task<BillDto> PayBillAsync(SecretValue key, string line, decimal? value, string description, string reference, CancellationToken cancellationToken) =>
        SendAsync<BillDto>(key, HttpMethod.Post, "bill", new { identificationField = line, value, description, externalReference = reference }, true, cancellationToken);

    /// <summary>A boleto payment.</summary>
    public Task<BillDto> GetBillAsync(SecretValue key, string id, CancellationToken cancellationToken) =>
        SendAsync<BillDto>(key, HttpMethod.Get, "bill/" + Uri.EscapeDataString(id), null, false, cancellationToken);

    /// <summary>The latest boleto payments made.</summary>
    public async Task<IReadOnlyList<BillDto>> ListBillsAsync(SecretValue key, CancellationToken cancellationToken) =>
        (await SendAsync<ListDto<BillDto>>(key, HttpMethod.Get, "bill?limit=100", null, false, cancellationToken).ConfigureAwait(false)).Data
        ?? throw Unexpected(false);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private async Task<T> SendAsync<T>(SecretValue key, HttpMethod method, string path, object? body, bool moves, CancellationToken cancellationToken)
        where T : class
    {
        Uri address = AccountOf(key) switch
        {
            PayerAccount.Real => RealAddress,
            PayerAccount.Test => TestAddress,
            _ => throw new PaymentException("A chave guardada não é do Asaas. Troque em Configurações, Finanças."),
        };
        using var request = new HttpRequestMessage(method, new Uri(address, path));
        request.Headers.TryAddWithoutValidation("access_token", key.Reveal());
        request.Headers.TryAddWithoutValidation("User-Agent", "Mystats/1.0");
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw await RefusalAsync(response, moves, cancellationToken).ConfigureAwait(false);
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false) ?? throw Unexpected(moves);
        }
        catch (JsonException)
        {
            // The message of a JsonException can quote the content, so it is not propagated.
            throw Unexpected(moves);
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
            or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError)
        {
            // There was no connection, so nothing was sent.
            throw new PaymentException("Não foi possível falar com o Asaas. Confira a internet e tente de novo.", PaymentProblem.Unavailable);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            if (!moves && cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw moves ? NoAnswer() : new PaymentException("O Asaas não respondeu. Tente de novo.", PaymentProblem.Unavailable);
        }
    }

    private static async Task<PaymentException> RefusalAsync(HttpResponseMessage response, bool moves, CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        if (status >= 500 || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.Conflict)
        {
            return moves ? NoAnswer() : new PaymentException("O Asaas está com problemas no momento. Tente de novo mais tarde.", PaymentProblem.Unavailable);
        }

        string reason = await ReasonAsync(response, cancellationToken).ConfigureAwait(false);
        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new PaymentException(
                "O Asaas recusou a chave. Ela pode ter sido apagada, desativada ou ter vencido.", PaymentProblem.KeyRefused),
            HttpStatusCode.Forbidden => new PaymentException(
                "O Asaas não deixou. Confira as permissões da chave e a lista de IPs autorizados.", PaymentProblem.KeyRefused),
            HttpStatusCode.TooManyRequests => new PaymentException(
                "O Asaas pediu para esperar um pouco antes de tentar de novo.", PaymentProblem.Unavailable),
            _ => new PaymentException(reason.Length > 0 ? "O Asaas recusou: " + reason : "O Asaas recusou o pedido."),
        };
    }

    // What the provider says is for the owner: "saldo insuficiente", "esta conta já foi paga".
    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            ErrorsDto? body = await response.Content.ReadFromJsonAsync<ErrorsDto>(Json, cancellationToken).ConfigureAwait(false);
            return Clean(body?.Errors?.FirstOrDefault()?.Description);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    /// <summary>A text of the provider in one line and of a bounded size.</summary>
    internal static string Clean(string? text)
    {
        string line = Spaces().Replace(text ?? string.Empty, " ").Trim();
        return line.Length <= MaxReason ? line : line[..MaxReason].TrimEnd() + "…";
    }

    private static PaymentException NoAnswer() => new("O Asaas não respondeu se pagou.", PaymentProblem.Uncertain);

    private static PaymentException Unexpected(bool moves) =>
        moves ? NoAnswer() : new PaymentException("O Asaas devolveu uma resposta inesperada.", PaymentProblem.Unavailable);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    internal sealed record BalanceDto(decimal? Balance);

    internal sealed record PixReceiverDto(string? Name, string? TradingName, string? CpfCnpj, string? IspbName);

    internal sealed record PixQuoteDto(
        decimal? Value, decimal? TotalValue, string? Finality, PixReceiverDto? Receiver, bool? CanBePaid, string? CannotBePaidReason);

    internal sealed record PixDto(string? Id, string? Status, decimal? Value, string? Description, string? RefusalReason);

    internal sealed record SlipDto(
        decimal? Value, string? CompanyName, string? BeneficiaryName, string? BeneficiaryCpfCnpj, decimal? TotalPaidValue);

    internal sealed record BillQuoteDto(string? MinimumScheduleDate, decimal? Fee, SlipDto? BankSlipInfo);

    internal sealed record BillDto(string? Id, string? Status, decimal? Value, string? ExternalReference, IReadOnlyList<string>? FailReasons);

    private sealed record ListDto<T>(IReadOnlyList<T>? Data);

    private sealed record ErrorsDto(IReadOnlyList<ErrorDto>? Errors);

    private sealed record ErrorDto(string? Code, string? Description);
}
