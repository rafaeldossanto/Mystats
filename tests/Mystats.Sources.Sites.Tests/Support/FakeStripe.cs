using System.Globalization;
using System.Net;
using System.Text.Json;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Sources.Sites.Tests.Support;

/// <summary>One movement of a fictitious account.</summary>
internal sealed record Movement(string Category, long Amount, long Fee, DateTimeOffset At, string Currency = "brl");

/// <summary>
/// A fake Stripe with one account per key. It answers like the real list: the window asked for, the newest first, a page at a
/// time. Every request is recorded, and nothing leaves the process.
/// </summary>
internal sealed class FakeStripe : HttpMessageHandler
{
    public const string Key = "rk_live_fake_1";
    public const string OtherKey = "rk_live_fake_2";

    public Dictionary<string, List<Movement>> Accounts { get; } = new(StringComparer.Ordinal) { [Key] = [], [OtherKey] = [] };

    /// <summary>What a key gets instead of its movements.</summary>
    public Dictionary<string, Func<HttpResponseMessage>> Failures { get; } = new(StringComparer.Ordinal);

    public List<(string Key, HttpMethod Method, Uri Address, IReadOnlyDictionary<string, string> Query)> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string key = request.Headers.Authorization is { Scheme: "Bearer", Parameter: { } value } ? value : "";
        Dictionary<string, string> query = request.RequestUri!.Query.TrimStart('?').Split('&')
            .Select(pair => pair.Split('=')).ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => Uri.UnescapeDataString(pair[1]), StringComparer.Ordinal);
        Requests.Add((key, request.Method, request.RequestUri, query));
        if (Failures.TryGetValue(key, out Func<HttpResponseMessage>? failure))
        {
            return Task.FromResult(failure());
        }

        long Bound(string name, long none) => query.TryGetValue(name, out string? text) ? long.Parse(text, CultureInfo.InvariantCulture) : none;
        var all = Accounts[key]
            .Select((m, i) => (Id: $"txn_{i}", Movement: m, Created: m.At.ToUnixTimeSeconds()))
            .Where(t => t.Created >= Bound("created[gte]", 0) && t.Created < Bound("created[lt]", long.MaxValue))
            .OrderByDescending(t => t.Created).ThenByDescending(t => t.Id, StringComparer.Ordinal)
            .ToList();
        int skip = query.TryGetValue("starting_after", out string? after) ? all.FindIndex(t => t.Id == after) + 1 : 0;
        var page = all.Skip(skip).Take((int)Bound("limit", 10)).ToList();
        return Task.FromResult(FakeCloudflareHandler.Json(JsonSerializer.Serialize(new
        {
            @object = "list",
            data = page.Select(t => new
            {
                id = t.Id,
                amount = t.Movement.Amount,
                fee = t.Movement.Fee,
                net = t.Movement.Amount - t.Movement.Fee,
                currency = t.Movement.Currency,
                created = t.Created,
                description = "never read",
                reporting_category = t.Movement.Category,
            }),
            has_more = skip + page.Count < all.Count,
        })));
    }

    public static HttpResponseMessage Refusal(HttpStatusCode status) => FakeCloudflareHandler.Json("""{"error":{"message":"names the key rk_live_***"}}""", status);
}

internal sealed class FakeSiteSalesRepository : ISiteSalesRepository
{
    public Dictionary<(string Site, string Day), SiteSalesDocument> Stored { get; } = [];

    public int Upserts { get; private set; }

    public Task<int> UpsertAsync(IReadOnlyCollection<SiteSalesDocument> days, CancellationToken cancellationToken = default)
    {
        Upserts++;
        foreach (SiteSalesDocument day in days)
        {
            Stored[(day.Site, day.Day)] = day;
        }

        return Task.FromResult(days.Count);
    }

    public Task<IReadOnlyList<SiteSalesDocument>> GetRangeAsync(string fromDay, string toDay, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SiteSalesDocument>>(Stored.Values
            .Where(d => string.CompareOrdinal(d.Day, fromDay) >= 0 && string.CompareOrdinal(d.Day, toDay) <= 0)
            .OrderBy(d => d.Day, StringComparer.Ordinal).ToList());
}
