using System.Security.Cryptography;
using System.Text;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Data.Documents;
using Mystats.Data.Repositories;

namespace Mystats.Sources.Sites.Sales;

/// <summary>
/// Reads, every hour, what each site with a Stripe key sold, and keeps a line per local day in <c>sites_sales</c>. All the
/// money of an account belongs to the site its key was given to.
/// <para>
/// A site read for the first time, or with another key, is read for the last 365 days, a window at a time, so an interrupted
/// first read goes on from where it stopped. After that, from two days before the last day read. Every day read is written,
/// even without movement. A problem with one site does not stop the others; the run then ends with that problem.
/// </para>
/// </summary>
internal sealed class SalesCollector(StripeClient client, ISiteKeyStore keys, ISiteSalesRepository sales) : ICollector
{
    /// <summary>Days read for a site with no data yet.</summary>
    public const int FirstRunDays = 365;

    /// <summary>Days read again before the last one stored.</summary>
    public const int RefreshDays = 2;

    /// <summary>The most days read before writing.</summary>
    public const int WindowDays = 31;

    // The clock around a day's midnight can jump; the movements of the hours around the window that are not of its days are dropped.
    private static readonly TimeSpan Margin = TimeSpan.FromHours(3);

    /// <inheritdoc />
    public string SourceId => SourceIds.SitesSales;

    /// <inheritdoc />
    public TimeSpan DefaultInterval { get; } = SourceDefaults.Interval(SourceIds.SitesSales);

    /// <inheritdoc />
    public async Task<int> CollectAsync(CollectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        var sites = context.Settings.Sites
            .Where(s => !string.IsNullOrWhiteSpace(s.Id))
            .DistinctBy(s => s.Id, StringComparer.Ordinal)
            .Select(s => (s.Id, Key: keys.Get(s.Id)))
            .Where(s => s.Key is not null)
            .ToList();
        if (sites.Count == 0)
        {
            throw new CollectorException(CollectorErrorKind.NotConfigured, "Nenhum site tem uma chave da Stripe.");
        }

        string first = DayKey.AddDays(context.Today, 1 - FirstRunDays);
        ILookup<string, SiteSalesDocument> stored = (await sales.GetRangeAsync(first, context.Today, cancellationToken).ConfigureAwait(false))
            .ToLookup(d => d.Site, StringComparer.Ordinal);

        int written = 0;
        CollectorException? problem = null;
        foreach ((string site, SecretValue? key) in sites)
        {
            string mark = MarkOf(key!);
            string? last = stored[site].Where(d => d.KeyMark == mark).Select(d => d.Day).Max(StringComparer.Ordinal);
            string from = last is null ? first : DayKey.AddDays(last, -RefreshDays);
            try
            {
                written += await ReadSiteAsync(site, key!, mark, string.CompareOrdinal(from, first) < 0 ? first : from, context, cancellationToken).ConfigureAwait(false);
            }
            catch (CollectorException ex) when (ex.Kind != CollectorErrorKind.Network)
            {
                // A refused key needs the owner; the other problems go away by themselves.
                problem = problem is { Kind: CollectorErrorKind.Unauthorized } ? problem : ex;
            }
        }

        return problem is null ? written : throw problem;
    }

    private async Task<int> ReadSiteAsync(string site, SecretValue key, string mark, string from, CollectionContext context, CancellationToken cancellationToken)
    {
        int written = 0;
        foreach (string[] days in DayKey.Range(from, context.Today).Chunk(WindowDays))
        {
            Dictionary<string, List<StripeTransaction>> byDay = days.ToDictionary(day => day, _ => new List<StripeTransaction>(), StringComparer.Ordinal);
            DateTimeOffset start = Midnight(days[0], context.Time) - Margin;
            DateTimeOffset end = Midnight(DayKey.AddDays(days[^1], 1), context.Time) + Margin;
            await foreach (StripeTransaction transaction in client.GetTransactionsAsync(key, start, end, cancellationToken).ConfigureAwait(false))
            {
                if (byDay.TryGetValue(DayKey.Of(DateTimeOffset.FromUnixTimeSeconds(transaction.Created), context.Time), out List<StripeTransaction>? day))
                {
                    day.Add(transaction);
                }
            }

            written += await sales.UpsertAsync(
                byDay.Select(day => new SiteSalesDocument { Site = site, Day = day.Key, KeyMark = mark, Amounts = SalesBook.Close(day.Value) }).ToList(),
                cancellationToken).ConfigureAwait(false);
        }

        return written;
    }

    private static DateTimeOffset Midnight(string day, TimeProvider time)
    {
        DateTime local = DayKey.Parse(day).ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, time.LocalTimeZone.GetUtcOffset(local)).ToUniversalTime();
    }

    private static string MarkOf(SecretValue key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key.Reveal())))[..8];
}
