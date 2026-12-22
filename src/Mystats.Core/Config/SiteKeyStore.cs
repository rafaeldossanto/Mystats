namespace Mystats.Core.Config;

/// <summary>
/// The Stripe key of each site. Every site that sells has its own Stripe account, so there is one key per site instead of a
/// fixed <see cref="SecretKey"/>. The keys live only in the vault of this PC: never in <c>settings.json</c>, in an environment
/// variable or in the server's vault.
/// </summary>
public interface ISiteKeyStore
{
    /// <summary>The key of a site, or <c>null</c> when it has none.</summary>
    SecretValue? Get(string siteId);

    /// <summary>Stores the key of a site.</summary>
    void Set(string siteId, string value);

    /// <summary>Removes the key of a site. Does nothing when there is none.</summary>
    void Delete(string siteId);
}

/// <summary>The default <see cref="ISiteKeyStore"/>, over the vault.</summary>
public sealed class SiteKeyStore(ISecretVault vault) : ISiteKeyStore
{
    /// <inheritdoc />
    public SecretValue? Get(string siteId) => vault.Read(VaultName(siteId)) is { Length: > 0 } value ? new SecretValue(value) : null;

    /// <inheritdoc />
    public void Set(string siteId, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        vault.Write(VaultName(siteId), value);
    }

    /// <inheritdoc />
    public void Delete(string siteId) => vault.Delete(VaultName(siteId));

    /// <summary>The vault entry of a site's key.</summary>
    public static string VaultName(string siteId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        return $"StripeKey:{siteId}";
    }
}
