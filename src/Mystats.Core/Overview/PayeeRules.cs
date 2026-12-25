using System.Globalization;
using System.Text;

namespace Mystats.Core.Overview;

/// <summary>
/// What the owner said about one payee, remembered for every past and future transaction of it. The provider gets some
/// categories wrong and cannot know that a charge comes back only next year.
/// </summary>
/// <param name="Payee">The payee as the owner picked it: a merchant, or a description when there is no merchant.</param>
/// <param name="Category">The right category, by its provider name (<see cref="FinanceCategories.KnownLabels"/>), or <c>null</c> to keep the provider's.</param>
/// <param name="Annual">Whether it charges once a year.</param>
public sealed record PayeeRule(string Payee, string? Category, bool Annual)
{
    /// <summary>What this payee's transactions have in common (<see cref="Payees.Key"/>).</summary>
    public string Key { get; } = Payees.Key(Payee);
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
public static class Payees
{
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
