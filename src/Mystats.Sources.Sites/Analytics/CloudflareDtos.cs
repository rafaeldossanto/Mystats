using System.Text.Json;
using System.Text.Json.Serialization;
using Mystats.Data.Documents;

namespace Mystats.Sources.Sites.Analytics;

/// <summary>The GraphQL envelope: <c>data</c> and the <c>errors</c> array. The error messages are never read: they can quote the query.</summary>
internal sealed class GraphQlEnvelope<T>
{
    [JsonPropertyName("data")]
    public T? Data { get; init; }

    [JsonPropertyName("errors")]
    public JsonElement Errors { get; init; }

    /// <summary>Whether <c>errors</c> is a non-empty array.</summary>
    public bool HasErrors => Errors.ValueKind == JsonValueKind.Array && Errors.GetArrayLength() > 0;
}

internal sealed class ZoneAnalyticsData
{
    [JsonPropertyName("viewer")]
    public ZoneViewer? Viewer { get; init; }
}

internal sealed class ZoneViewer
{
    [JsonPropertyName("zones")]
    public List<ZoneNode>? Zones { get; init; }
}

internal sealed class ZoneNode
{
    [JsonPropertyName("httpRequests1dGroups")]
    public List<ZoneDayGroup>? Days { get; init; }

    [JsonPropertyName("pages")]
    public List<AdaptiveGroup>? Pages { get; init; }

    [JsonPropertyName("assets")]
    public List<AdaptiveGroup>? Assets { get; init; }
}

internal sealed class ZoneDayGroup
{
    [JsonPropertyName("dimensions")]
    public GroupDimensions? Dimensions { get; init; }

    [JsonPropertyName("sum")]
    public ZoneSums? Sum { get; init; }

    [JsonPropertyName("uniq")]
    public ZoneUniques? Uniq { get; init; }
}

internal sealed class ZoneSums
{
    [JsonPropertyName("requests")]
    public long? Requests { get; init; }

    [JsonPropertyName("bytes")]
    public long? Bytes { get; init; }

    [JsonPropertyName("countryMap")]
    public List<ZoneCountry>? Countries { get; init; }
}

internal sealed class ZoneCountry
{
    [JsonPropertyName("clientCountryName")]
    public string? Country { get; init; }

    [JsonPropertyName("requests")]
    public long? Requests { get; init; }
}

internal sealed class ZoneUniques
{
    [JsonPropertyName("uniques")]
    public long? Uniques { get; init; }
}

internal sealed class GroupDimensions
{
    [JsonPropertyName("date")]
    public string? Date { get; init; }

    [JsonPropertyName("countryName")]
    public string? Country { get; init; }

    [JsonPropertyName("requestPath")]
    public string? Path { get; init; }

    [JsonPropertyName("refererHost")]
    public string? Referrer { get; init; }

    [JsonPropertyName("clientRequestPath")]
    public string? ZonePath { get; init; }

    [JsonPropertyName("userAgent")]
    public string? UserAgent { get; init; }
}

internal sealed class WebAnalyticsData
{
    [JsonPropertyName("viewer")]
    public WebAnalyticsViewer? Viewer { get; init; }
}

internal sealed class WebAnalyticsViewer
{
    [JsonPropertyName("accounts")]
    public List<AccountNode>? Accounts { get; init; }
}

internal sealed class AccountNode
{
    [JsonPropertyName("rumPageloadEventsAdaptiveGroups")]
    public List<AdaptiveGroup>? Days { get; init; }

    [JsonPropertyName("countries")]
    public List<AdaptiveGroup>? Countries { get; init; }

    [JsonPropertyName("pages")]
    public List<AdaptiveGroup>? Pages { get; init; }

    [JsonPropertyName("referrers")]
    public List<AdaptiveGroup>? Referrers { get; init; }
}

/// <summary>A row of an adaptive (sampled) dataset, of the zone or of Web Analytics.</summary>
internal sealed class AdaptiveGroup
{
    [JsonPropertyName("count")]
    public long? Count { get; init; }

    [JsonPropertyName("sum")]
    public AdaptiveSums? Sum { get; init; }

    [JsonPropertyName("avg")]
    public AdaptiveAverages? Average { get; init; }

    [JsonPropertyName("dimensions")]
    public GroupDimensions? Dimensions { get; init; }
}

internal sealed class AdaptiveSums
{
    [JsonPropertyName("visits")]
    public long? Visits { get; init; }
}

internal sealed class AdaptiveAverages
{
    [JsonPropertyName("sampleInterval")]
    public double? SampleInterval { get; init; }
}

/// <summary>One day of a zone, as Cloudflare counted it (UTC day).</summary>
internal sealed record ZoneDay(string Day, long Requests, long UniqueVisitors, long Bytes, IReadOnlyList<SiteCountryDocument> Countries);

/// <summary>One day of a Web Analytics site, as Cloudflare counted it (UTC day).</summary>
internal sealed record WebAnalyticsDay(
    string Day,
    long Visits,
    long PageViews,
    IReadOnlyList<SiteCountryDocument> Countries,
    IReadOnlyList<SitePageDocument> Pages,
    IReadOnlyList<SiteReferrerDocument> Referrers);
