using Mystats.Core.Collection;
using Mystats.Core.Config;

namespace Mystats.Sources.Sites.Sales;

/// <summary>Tells whether a Stripe key can be used, before it is stored.</summary>
public interface ISalesKeyCheck
{
    /// <summary>What is wrong with the key, in Portuguese, or <c>null</c> when it can be stored.</summary>
    Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>
/// The default <see cref="ISalesKeyCheck"/>. Only a restricted key of the live mode is accepted: a secret key could move money,
/// and a test one brings sales that did not happen. Then Stripe is asked for one movement; only a refusal counts as a problem,
/// so a key can be stored without internet.
/// </summary>
internal sealed class SalesKeyCheck(StripeClient client) : ISalesKeyCheck
{
    /// <inheritdoc />
    public async Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.StartsWith("sk_", StringComparison.Ordinal))
        {
            return "Esta é a chave secreta, que pode movimentar dinheiro. Crie na Stripe uma chave restrita, só de leitura.";
        }

        if (key.StartsWith("rk_test_", StringComparison.Ordinal))
        {
            return "Esta chave é do modo de teste. Crie a chave restrita com o modo de teste desligado.";
        }

        // A header takes only these characters, so anything else is a paste gone wrong.
        if (!key.StartsWith("rk_live_", StringComparison.Ordinal) || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            return "Uma chave restrita da Stripe começa com rk_live_. Confira se copiou a chave inteira.";
        }

        try
        {
            await client.CheckAsync(new SecretValue(key), cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (CollectorException ex)
        {
            return ex.Kind == CollectorErrorKind.Unauthorized ? ex.Message : null;
        }
    }
}
