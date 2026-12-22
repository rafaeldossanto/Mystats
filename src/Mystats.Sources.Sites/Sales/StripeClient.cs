using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mystats.Core.Collection;
using Mystats.Core.Config;

namespace Mystats.Sources.Sites.Sales;

/// <summary>One movement of a Stripe balance: a payment, a refund, a fee, a payout… Amounts are in the smallest unit of the currency.</summary>
internal sealed record StripeTransaction
{
    /// <summary>The id, which is also the cursor of the next page.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    /// <summary>The amount before the fee; negative when the money leaves.</summary>
    [JsonPropertyName("amount")]
    public long Amount { get; init; }

    /// <summary>What Stripe kept of it.</summary>
    [JsonPropertyName("fee")]
    public long Fee { get; init; }

    /// <summary>ISO 4217 code, in lower case.</summary>
    [JsonPropertyName("currency")]
    public string Currency { get; init; } = "";

    /// <summary>When it happened, in seconds since 1970.</summary>
    [JsonPropertyName("created")]
    public long Created { get; init; }

    /// <summary>What it is, for accounting: https://docs.stripe.com/reports/reporting-categories.</summary>
    [JsonPropertyName("reporting_category")]
    public string Category { get; init; } = "";
}

/// <summary>
/// The one thing read from Stripe: the movements of an account's balance (<c>GET /v1/balance_transactions</c>), with a
/// restricted key that can only read the balance. Nothing about customers or cards is in them.
/// <para>
/// A failure is a <see cref="CollectorException"/> with a fixed Portuguese message: never a key, a site, an amount or a URL.
/// This class does not log.
/// </para>
/// </summary>
internal sealed class StripeClient(HttpClient http, TimeProvider time)
{
    /// <summary>The API's address.</summary>
    public static readonly Uri BaseAddress = new("https://api.stripe.com/");

    /// <summary>The per-request timeout the DI registration sets on the <see cref="HttpClient"/>.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The most movements Stripe gives per page.</summary>
    public const int PageSize = 100;

    /// <summary>The movements from <paramref name="from"/> (included) to <paramref name="to"/> (excluded), the newest first.</summary>
    public async IAsyncEnumerable<StripeTransaction> GetTransactionsAsync(
        SecretValue key, DateTimeOffset from, DateTimeOffset to, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string window = $"v1/balance_transactions?limit={PageSize}&created%5Bgte%5D={from.ToUnixTimeSeconds()}&created%5Blt%5D={to.ToUnixTimeSeconds()}";
        string? last = null;
        while (true)
        {
            StripePage page = await GetAsync(key, last is null ? window : $"{window}&starting_after={Uri.EscapeDataString(last)}", cancellationToken).ConfigureAwait(false);
            foreach (StripeTransaction transaction in page.Data)
            {
                yield return transaction;
            }

            if (!page.HasMore)
            {
                yield break;
            }

            // Without a new cursor the next page would be this one again.
            string? next = page.Data.Count > 0 ? page.Data[^1].Id : null;
            if (string.IsNullOrEmpty(next) || next == last)
            {
                throw Unexpected();
            }

            last = next;
        }
    }

    /// <summary>Asks for one movement, to learn whether the key works.</summary>
    public Task CheckAsync(SecretValue key, CancellationToken cancellationToken) => GetAsync(key, "v1/balance_transactions?limit=1", cancellationToken);

    private async Task<StripePage> GetAsync(SecretValue key, string address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Reveal());
        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            ThrowForStatus(response);
            return await response.Content.ReadFromJsonAsync<StripePage>(cancellationToken).ConfigureAwait(false) is { Data: not null } page ? page : throw Unexpected();
        }
        catch (JsonException)
        {
            // The message of a JsonException can quote the content, so it is not propagated.
            throw Unexpected();
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Network failure, or HttpClient's own timeout (a cancellation the caller did not ask for).
            throw new CollectorException(CollectorErrorKind.Network, "Não foi possível falar com a Stripe.");
        }
    }

    private void ThrowForStatus(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => new CollectorException(
                CollectorErrorKind.Unauthorized, "A Stripe recusou a chave. Ela pode ter sido apagada ou ter vencido."),
            HttpStatusCode.Forbidden => new CollectorException(
                CollectorErrorKind.Unauthorized, "A chave da Stripe não tem a permissão de leitura do saldo (Balance)."),
            HttpStatusCode.TooManyRequests => new CollectorException(
                CollectorErrorKind.RateLimited, "A Stripe pediu para esperar antes de uma nova leitura.", RetryAfterOf(response)),
            >= HttpStatusCode.InternalServerError => new CollectorException(CollectorErrorKind.ProviderError, "A Stripe está com problemas no momento."),
            _ => new CollectorException(CollectorErrorKind.ProviderError, "A Stripe recusou a consulta."),
        };
    }

    private TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        RetryConditionHeaderValue? header = response.Headers.RetryAfter;
        TimeSpan? wait = header?.Delta ?? (header?.Date is { } date ? date - time.GetUtcNow() : null);
        return wait is { } value && value < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private static CollectorException Unexpected() =>
        new(CollectorErrorKind.ProviderError, "A Stripe devolveu uma resposta inesperada.");

    private sealed record StripePage(
        [property: JsonPropertyName("data")] IReadOnlyList<StripeTransaction> Data,
        [property: JsonPropertyName("has_more")] bool HasMore);
}
