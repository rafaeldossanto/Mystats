using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mystats.Core.Overview;

/// <summary>
/// What the owner said about one payee, remembered for every past and future transaction of it. The provider gets some
/// categories wrong and cannot know that a charge comes back only next year.
/// </summary>
/// <param name="Payee">The payee as the owner picked it: a merchant, or a description when there is no merchant.</param>
/// <param name="Category">The right category, by its provider name (<see cref="FinanceCategories.KnownLabels"/>), or <c>null</c> to keep the provider's.</param>
/// <param name="Annual">Whether it charges once a year.</param>
/// <param name="Subscription">Whether it is a subscription, or <c>null</c> to let <see cref="SubscriptionRules"/> tell.</param>
/// <param name="Name">What the owner calls the subscription, or <c>null</c> to use the service's name or the bank's text.</param>
public sealed record PayeeRule(string Payee, string? Category, bool Annual, bool? Subscription = null, string? Name = null)
{
    /// <summary>What this payee's transactions have in common (<see cref="Payees.Key"/>).</summary>
    public string Key { get; } = Payees.Key(Payee);

    /// <summary>Whether it changes nothing, and so is not worth keeping. A name alone names nothing.</summary>
    public bool SaysNothing => Category is null && !Annual && Subscription is null;
}

/// <summary>A payee of the last months, for the owner to pick one.</summary>
/// <param name="Name">The way it was written last.</param>
/// <param name="Category">The category in use, corrected when there is a rule.</param>
/// <param name="LastDay">The day of its last charge, <c>yyyy-MM-dd</c>.</param>
/// <param name="LastAmount">The amount of its last charge.</param>
public sealed record PayeeOption(string Name, string? Category, string LastDay, decimal LastAmount);

/// <summary>The rules of the owner and the payees they can be about.</summary>
/// <param name="Rules">The rules, by payee.</param>
/// <param name="Payees">Who charged in the last months, the latest first.</param>
public sealed record PayeeRuleBook(IReadOnlyList<PayeeRule> Rules, IReadOnlyList<PayeeOption> Payees);

/// <summary>Reads and changes the rules of the owner.</summary>
public interface IPayeeRuleEditor
{
    /// <summary>The rules and the payees of the last months.</summary>
    Task<PayeeRuleBook> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a rule in the place of the payee's earlier one. A rule that says nothing removes it.</summary>
    Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default);

    /// <summary>Forgets what was said about a payee. Returns whether there was a rule.</summary>
    Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default);
}

/// <summary>Telling payees apart by the text the bank wrote.</summary>
public static partial class Payees
{
    /// <summary>
    /// A payee without what the bank writes around it: "PIX QR CODE DINAMICO - DES CLUBE EXEMPLO 14/11 - DOCTO: 123" is
    /// "Clube Exemplo". The text as it came when nothing else is left.
    /// </summary>
    public static string ShortName(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        string text = Spaces().Replace(label, " ").Trim();
        string name = Around().Replace(Tail().Replace(text, ""), "").Trim(' ', '-', '*', ':', '.');
        if (Key(name).Length == 0)
        {
            return text;
        }

        // The dot of "S.A." went with the trimming.
        name = name.EndsWith("S.A", StringComparison.OrdinalIgnoreCase) ? name + "." : name;
        if (name.Any(char.IsLower))
        {
            return name;
        }

        CultureInfo culture = CultureInfo.GetCultureInfo("pt-BR");
        return Links().Replace(culture.TextInfo.ToTitleCase(name.ToLower(culture)), m => m.Value.ToLower(culture));
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^(?:(?:compra(?: no| com)?(?: cart[aã]o)?(?: de)?(?: cr[eé]dito| d[eé]bito)?(?: visa| elo| master(?:card)?)?|pix(?: qr ?code)?(?: din[aâ]mico| est[aá]tico| autom[aá]tico| enviado)?|pagamento(?: de)?(?: boleto)?|boleto|d[eé]bito autom[aá]tico|assinatura|des|dl|pag|mp|pg)\b[\s*:.-]*)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Around();

    [GeneratedRegex(@"\s*(?:-\s*)?\bdocto\b.*$|(?:\s+\d{1,2}/\d{1,2}(?:/\d{2,4})?|\s+\d{3,})+(?=\s*(?:$|-\s*docto\b)).*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tail();

    [GeneratedRegex(@"(?<= )(?:De|Da|Do|Das|Dos|E)(?= )")]
    private static partial Regex Links();

    /// <summary>
    /// The key two charges share when they went to the same payee: the text folded (case and accents ignored) without digits
    /// or punctuation, so "NETFLIX.COM 12/03" and "Netflix.com 14/04" are one payee. Empty when it has no letters.
    /// </summary>
    public static string Key(string? text)
    {
        string folded = Fold(text ?? "");
        var builder = new StringBuilder(folded.Length);
        bool space = false;
        foreach (char c in folded)
        {
            if (char.IsLetter(c))
            {
                if (space && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(c);
                space = false;
            }
            else
            {
                space = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>Text folded for search: lower case, without accents, spaces collapsed.</summary>
    public static string Fold(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        bool space = false;
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                space = builder.Length > 0;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
