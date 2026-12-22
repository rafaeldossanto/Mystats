using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Mystats.App.ViewModels;

/// <summary>One site in the Settings page: a line of the list, and the form that opens under it.</summary>
public sealed partial class SiteRow : ObservableObject
{
    private bool _suggesting;
    private bool _idWasTyped;

    /// <summary>
    /// Stable id used in the database: it ties the site to its history. A new site gets one from its name or address, which
    /// can be changed until it is saved.
    /// </summary>
    [ObservableProperty]
    private string _id = string.Empty;

    /// <summary>Display name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    private string _name = string.Empty;

    /// <summary>Public URL.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyPropertyChangedFor(nameof(Address))]
    private string _url = string.Empty;

    /// <summary>Cloudflare zone id (optional).</summary>
    [ObservableProperty]
    private string _zoneId = string.Empty;

    /// <summary>Cloudflare Web Analytics site tag (optional).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisitsText))]
    [NotifyPropertyChangedFor(nameof(VisitsTone))]
    private string _webAnalyticsTag = string.Empty;

    /// <summary>Cloudflare account id: the Web Analytics needs it beside the site tag.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VisitsText))]
    [NotifyPropertyChangedFor(nameof(VisitsTone))]
    private string _accountId = string.Empty;

    /// <summary>Whether the site was added and not saved yet.</summary>
    [ObservableProperty]
    private bool _isNew;

    /// <summary>Whether its form is open.</summary>
    [ObservableProperty]
    private bool _isEditing;

    /// <summary>Whether the part of the form about visits is open.</summary>
    [ObservableProperty]
    private bool _showsVisits;

    /// <summary>Whether the part of the form about sales is open.</summary>
    [ObservableProperty]
    private bool _showsSales;

    /// <summary>
    /// The Stripe key of the site; <c>null</c> until the site is saved. It goes straight to the vault, so it is not one of the
    /// changes that wait for "Salvar".
    /// </summary>
    public SecretFieldViewModel? StripeKey { get; init; }

    /// <summary>Whether the search of the list keeps the site on screen.</summary>
    [ObservableProperty]
    private bool _isShown = true;

    /// <summary>What is wrong with the site, found when saving.</summary>
    [ObservableProperty]
    private string _error = string.Empty;

    /// <summary>The first line: the name, else the address.</summary>
    public string Heading => Name.Trim() is { Length: > 0 } name ? name : Address.Length > 0 ? Address : "Novo site";

    /// <summary>The address without the scheme.</summary>
    public string Address
    {
        get
        {
            string url = Url.Trim();
            int scheme = url.IndexOf("://", StringComparison.Ordinal);
            return (scheme < 0 ? url : url[(scheme + 3)..]).TrimEnd('/');
        }
    }

    /// <summary>
    /// Whether the panel gets the site's visits. They come from the Web Analytics, which needs the site tag and the account;
    /// the zone alone brings requests and unique visitors, not visits.
    /// </summary>
    public string VisitsText => !HasTag ? "sem visitas" : HasAccount ? "conta visitas" : "falta o ID da conta";

    /// <summary>How <see cref="VisitsText"/> is colored.</summary>
    public Tone VisitsTone => HasTag && !HasAccount ? Tone.Warning : Tone.Neutral;

    /// <summary>Whether the user typed the id, so it no longer follows the name.</summary>
    public bool IdWasTyped => _idWasTyped;

    /// <summary>Whether nothing was typed.</summary>
    public bool IsBlank => new[] { Id, Name, Url, ZoneId, WebAnalyticsTag }.All(string.IsNullOrWhiteSpace);

    private bool HasTag => !string.IsNullOrWhiteSpace(WebAnalyticsTag);

    private bool HasAccount => !string.IsNullOrWhiteSpace(AccountId);

    /// <summary>An id made from a name or an address: lower case, without accents, words joined by hyphens.</summary>
    public static string SuggestId(string text)
    {
        var id = new StringBuilder();
        foreach (char letter in text.Trim().Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(letter))
            {
                id.Append(char.ToLowerInvariant(letter));
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark && id.Length > 0 && id[^1] != '-')
            {
                id.Append('-');
            }
        }

        return id.ToString().Trim('-');
    }

    /// <summary>
    /// The address as it is stored: <c>https://</c> goes in front of one typed without a scheme ("exemplo.com.br").
    /// </summary>
    public static string CompleteUrl(string text)
    {
        string url = text.Trim();
        return !url.Contains("://", StringComparison.Ordinal) && url.Contains('.') && !url.Contains(' ') ? $"https://{url}" : url;
    }

    /// <summary>Puts a suggested id in the form, without counting it as typed.</summary>
    public void Suggest(string id)
    {
        _suggesting = true;
        Id = id;
        _suggesting = false;
    }

    partial void OnIdChanged(string value)
    {
        if (!_suggesting)
        {
            _idWasTyped = value.Trim().Length > 0;
        }
    }

    partial void OnNameChanged(string value) => FollowName();

    partial void OnUrlChanged(string value) => FollowName();

    private void FollowName()
    {
        if (IsNew && !_idWasTyped)
        {
            Suggest(SuggestId(Name.Trim().Length > 0 ? Name : Address));
        }
    }
}
