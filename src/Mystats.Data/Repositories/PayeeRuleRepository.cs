using Mystats.Core.Overview;
using Mystats.Core.Security;
using Mystats.Data.Documents;
using MongoDB.Driver;

namespace Mystats.Data.Repositories;

/// <summary>What the owner said about payees (<c>finance_payee_rules</c>).</summary>
public interface IPayeeRuleRepository
{
    /// <summary>Every rule, one per payee. A rule that does not decrypt is left out.</summary>
    Task<IReadOnlyList<PayeeRule>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a rule in the place of the payee's earlier one. A rule that says nothing removes it.</summary>
    Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default);

    /// <summary>Deletes the rule of a payee. Returns whether there was one.</summary>
    Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IPayeeRuleRepository" />
/// <remarks>
/// The payee is personal data, so it is encrypted like a transaction's description, and the document has a random key instead
/// of one that could be guessed back. There are few rules: a payee is found by reading them all.
/// </remarks>
public sealed class PayeeRuleRepository : RepositoryBase<FinancePayeeRuleDocument>, IPayeeRuleRepository
{
    /// <summary>Encryption context of the payee field.</summary>
    public const string PayeeContext = "finance_payee_rules.payee";

    /// <summary>Encryption context of the name field.</summary>
    public const string NameContext = "finance_payee_rules.name";

    private readonly IFieldProtector _protector;
    private readonly TimeProvider _time;

    /// <summary>Creates the repository.</summary>
    public PayeeRuleRepository(MystatsDatabase database, IFieldProtector protector, TimeProvider time)
        : base(database, CollectionNames.FinancePayeeRules)
    {
        _protector = protector;
        _time = time;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayeeRule>> GetAllAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken).ConfigureAwait(false))
            .Select(r => r.Rule)
            .DistinctBy(r => r.Key, StringComparer.Ordinal)
            .OrderBy(r => r.Key, StringComparer.Ordinal)
            .ToList();

    /// <inheritdoc />
    public async Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Key.Length == 0)
        {
            throw new ArgumentException("A payee needs letters.", nameof(rule));
        }

        if (rule.SaysNothing)
        {
            await RemoveAsync(rule.Payee, cancellationToken).ConfigureAwait(false);
            return;
        }

        // The new one first: if the second step fails, the newest rule still wins on the next read.
        string id = Guid.NewGuid().ToString("N");
        await Collection.InsertOneAsync(
            new FinancePayeeRuleDocument
            {
                RuleId = id,
                PayeeCipher = _protector.Protect(rule.Payee.Trim(), PayeeContext),
                Category = rule.Category,
                Annual = rule.Annual,
                Subscription = rule.Subscription,
                NameCipher = string.IsNullOrWhiteSpace(rule.Name) ? null : _protector.Protect(rule.Name.Trim(), NameContext),
                UpdatedAt = _time.GetUtcNow(),
            },
            cancellationToken: cancellationToken).ConfigureAwait(false);
        await DeleteAsync(rule.Key, id, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default) =>
        await DeleteAsync(Payees.Key(payee), null, cancellationToken).ConfigureAwait(false) > 0;

    private async Task<long> DeleteAsync(string key, string? keepId, CancellationToken cancellationToken)
    {
        List<string> ids = (await ReadAsync(cancellationToken).ConfigureAwait(false))
            .Where(r => r.Rule.Key == key && r.Id != keepId)
            .Select(r => r.Id)
            .ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        DeleteResult result = await Collection
            .DeleteManyAsync(Builders<FinancePayeeRuleDocument>.Filter.In(d => d.RuleId, ids), cancellationToken)
            .ConfigureAwait(false);
        return result.DeletedCount;
    }

    private async Task<List<(string Id, PayeeRule Rule)>> ReadAsync(CancellationToken cancellationToken)
    {
        List<FinancePayeeRuleDocument> documents = await Collection
            .Find(FilterDefinition<FinancePayeeRuleDocument>.Empty)
            .SortByDescending(d => d.UpdatedAt)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var rules = new List<(string, PayeeRule)>(documents.Count);
        foreach (FinancePayeeRuleDocument document in documents)
        {
            try
            {
                rules.Add((document.RuleId, new PayeeRule(
                    _protector.Unprotect(document.PayeeCipher, PayeeContext),
                    document.Category,
                    document.Annual,
                    document.Subscription,
                    document.NameCipher is null ? null : _protector.Unprotect(document.NameCipher, NameContext))));
            }
            catch (FieldProtectionException)
            {
                // Written with another data key: it says nothing about any payee this install can read.
            }
        }

        return rules;
    }
}
