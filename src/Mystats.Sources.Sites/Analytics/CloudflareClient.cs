using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Data.Documents;

namespace Mystats.Sources.Sites.Analytics;

/// <summary>
/// The Cloudflare GraphQL Analytics API (<c>POST https://api.cloudflare.com/client/v4/graphql</c>, bearer token): two
/// queries, one per dataset, one site at a time.
/// <para>
/// Failures that stop the whole run (token refused, rate limit, network, an unreadable answer) are a
/// <see cref="CollectorException"/> with a fixed Portuguese message. A GraphQL <c>errors</c> array in an HTTP 200 answer
/// concerns one dataset of one site (not in the plan, window too large, zone not visible to the token) and makes the method
/// return <c>null</c>, so the collector goes on with the other sites. No message ever has a domain, zone, account or token,
/// and this class does not log.
/// </para>
/// </summary>
internal sealed class CloudflareClient
{
    /// <summary>The API's address.</summary>
    public static readonly Uri BaseAddress = new("https://api.cloudflare.com/client/v4/");

    /// <summary>The per-request timeout the DI registration sets on the <see cref="HttpClient"/>.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    // The GraphQL API wants the query on one line. Tags go in variables, never in the text. "limit: 40" covers the 30-day window.
    private const string ZoneQuery =
        "query ($zoneTag: string, $from: Date!, $to: Date!) { viewer { zones(filter: { zoneTag: $zoneTag }) { "
        + "httpRequests1dGroups(limit: 40, filter: { date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) { "
        + "dimensions { date } sum { requests pageViews bytes countryMap { clientCountryName requests } } uniq { uniques } } } } }";

    // The countries are the same dataset again, under an alias: a row per day and country (5,000 cover 30 days).
    private const string WebAnalyticsQuery =
        "query ($accountTag: string, $siteTag: string, $from: Date!, $to: Date!) { viewer { accounts(filter: { accountTag: $accountTag }) { "
        + "rumPageloadEventsAdaptiveGroups(limit: 40, filter: { siteTag: $siteTag, date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) { "
        + "count sum { visits } dimensions { date } } "
        + "countries: rumPageloadEventsAdaptiveGroups(limit: 5000, filter: { siteTag: $siteTag, date_geq: $from, date_leq: $to }, orderBy: [date_ASC]) { "
        + "count dimensions { date countryName } } } } }";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http;
    private readonly ISecretStore _secrets;
    private readonly TimeProvider _time;

    /// <summary>Creates the client over an <see cref="HttpClient"/> whose <c>BaseAddress</c> is <see cref="BaseAddress"/>.</summary>
    public CloudflareClient(HttpClient http, ISecretStore secrets, TimeProvider time)
    {
        _http = http;
        _secrets = secrets;
        _time = time;
    }

    /// <summary>Throws <see cref="CollectorErrorKind.NotConfigured"/> when there is no token.</summary>
    public void EnsureConfigured()
    {
        if (!_secrets.IsConfigured(SecretKey.CloudflareApiToken))
        {
            throw new CollectorException(CollectorErrorKind.NotConfigured, "O token da Cloudflare não está configurado.");
        }
    }

    /// <summary>The zone dataset <c>httpRequests1dGroups</c> for the days <paramref name="from"/> to <paramref name="to"/>; <c>null</c> on a GraphQL error.</summary>
    public async Task<IReadOnlyList<ZoneDay>?> GetZoneDaysAsync(string zoneTag, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        GraphQlEnvelope<ZoneAnalyticsData> answer = await PostAsync<ZoneAnalyticsData>(
            ZoneQuery, new Dictionary<string, string> { ["zoneTag"] = zoneTag, ["from"] = DayKey.ToText(from), ["to"] = DayKey.ToText(to) },
            cancellationToken).ConfigureAwait(false);

        List<ZoneDayGroup>? groups = answer.HasErrors ? null : answer.Data?.Viewer?.Zones?.FirstOrDefault()?.Days;
        if (groups is null)
        {
            return null; // errors, or a zone the token cannot see (an empty "zones" list)
        }

        var days = new List<ZoneDay>(groups.Count);
        foreach (ZoneDayGroup group in groups)
        {
            if (!TryDay(group.Dimensions, out string day))
            {
                return null;
            }

            days.Add(new ZoneDay(day, group.Sum?.Requests ?? 0, group.Sum?.PageViews ?? 0, group.Uniq?.Uniques ?? 0, group.Sum?.Bytes ?? 0,
                Countries((group.Sum?.Countries ?? []).Select(c => (c.Country, c.Requests)))));
        }

        return days;
    }

    /// <summary>The Web Analytics dataset <c>rumPageloadEventsAdaptiveGroups</c> of one site; <c>null</c> on a GraphQL error.</summary>
    public async Task<IReadOnlyList<WebAnalyticsDay>?> GetWebAnalyticsDaysAsync(
        string accountTag, string siteTag, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        GraphQlEnvelope<WebAnalyticsData> answer = await PostAsync<WebAnalyticsData>(
            WebAnalyticsQuery,
            new Dictionary<string, string> { ["accountTag"] = accountTag, ["siteTag"] = siteTag, ["from"] = DayKey.ToText(from), ["to"] = DayKey.ToText(to) },
            cancellationToken).ConfigureAwait(false);

        AccountNode? account = answer.HasErrors ? null : answer.Data?.Viewer?.Accounts?.FirstOrDefault();
        if (account?.Days is not { } groups)
        {
            return null;
        }

        ILookup<string?, WebAnalyticsDayGroup> countries = (account.Countries ?? []).ToLookup(g => g.Dimensions?.Date, StringComparer.Ordinal);

        var days = new List<WebAnalyticsDay>(groups.Count);
        foreach (WebAnalyticsDayGroup group in groups)
        {
            if (!TryDay(group.Dimensions, out string day))
            {
                return null;
            }

            days.Add(new WebAnalyticsDay(day, group.Sum?.Visits ?? 0, group.Count ?? 0,
                Countries(countries[group.Dimensions!.Date].Select(c => (c.Dimensions?.Country, c.Count)))));
        }

        return days;
    }

    /// <summary>The countries with traffic, one line each; a row without a country is left out.</summary>
    private static List<SiteCountryDocument> Countries(IEnumerable<(string? Country, long? Count)> rows) => rows
        .Where(r => r is { Country.Length: > 0, Count: > 0 })
        .GroupBy(r => r.Country!, StringComparer.Ordinal)
        .Select(g => new SiteCountryDocument { Country = g.Key, Count = g.Sum(r => r.Count!.Value) })
        .ToList();

    private static bool TryDay(DateDimension? dimension, out string day)
    {
        day = "";
        if (dimension?.Date is not { } text
            || !DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            return false;
        }

        day = DayKey.ToText(parsed);
        return true;
    }

    private async Task<GraphQlEnvelope<T>> PostAsync<T>(string query, Dictionary<string, string> variables, CancellationToken cancellationToken)
        where T : class
    {
        SecretValue token = _secrets.Get(SecretKey.CloudflareApiToken)
            ?? throw new CollectorException(CollectorErrorKind.NotConfigured, "O token da Cloudflare não está configurado.");

        using var request = new HttpRequestMessage(HttpMethod.Post, "graphql")
        {
            Content = JsonContent.Create(new { query, variables }, options: Json),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Reveal());
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using HttpResponseMessage response = await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken).ConfigureAwait(false);
            ThrowForStatus(response);
            return await response.Content.ReadFromJsonAsync<GraphQlEnvelope<T>>(Json, cancellationToken).ConfigureAwait(false)
                ?? throw Unexpected();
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
            throw new CollectorException(CollectorErrorKind.Network, "Não foi possível falar com a Cloudflare.");
        }
    }

    private void ThrowForStatus(HttpResponseMessage response)
    {
        HttpStatusCode status = response.StatusCode;
        int code = (int)status;
        if (code is >= 200 and < 300)
        {
            return;
        }

        throw status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => new CollectorException(
                CollectorErrorKind.Unauthorized,
                "A Cloudflare recusou o acesso. Confira o token e as permissões de leitura de Analytics."),
            HttpStatusCode.TooManyRequests => new CollectorException(
                CollectorErrorKind.RateLimited, "A Cloudflare pediu para esperar antes de uma nova leitura.", RetryAfterOf(response)),
            _ when code >= 500 => new CollectorException(CollectorErrorKind.ProviderError, "A Cloudflare está com problemas no momento."),
            _ => new CollectorException(CollectorErrorKind.ProviderError, "A Cloudflare recusou a consulta."),
        };
    }

    private TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        RetryConditionHeaderValue? header = response.Headers.RetryAfter;
        TimeSpan? wait = header?.Delta ?? (header?.Date is { } date ? date - _time.GetUtcNow() : null);
        return wait is { } value && value < TimeSpan.Zero ? TimeSpan.Zero : wait;
    }

    private static CollectorException Unexpected() =>
        new(CollectorErrorKind.ProviderError, "A Cloudflare devolveu uma resposta inesperada.");
}
