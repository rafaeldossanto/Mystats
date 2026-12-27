namespace Mystats.Core.Config;

/// <summary>
/// The Asaas API key, which can pay bills with real money. It lives only in the vault of this PC. It is not a
/// <see cref="SecretKey"/> on purpose: those can come from an environment variable and are copied to the server's vault.
/// </summary>
public interface IPaymentKeyStore
{
    /// <summary>Raised after the key was stored or removed.</summary>
    event EventHandler? Changed;

    /// <summary>The key, or <c>null</c> when there is none.</summary>
    SecretValue? Get();

    /// <summary>Stores the key.</summary>
    void Set(string value);

    /// <summary>Removes the key. Does nothing when there is none.</summary>
    void Delete();
}

/// <summary>The default <see cref="IPaymentKeyStore"/>, over the vault.</summary>
public sealed class PaymentKeyStore(ISecretVault vault) : IPaymentKeyStore
{
    /// <summary>The vault entry of the key.</summary>
    public const string VaultName = "AsaasKey";

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public SecretValue? Get() => vault.Read(VaultName) is { Length: > 0 } value ? new SecretValue(value) : null;

    /// <inheritdoc />
    public void Set(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        vault.Write(VaultName, value);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Delete()
    {
        vault.Delete(VaultName);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
