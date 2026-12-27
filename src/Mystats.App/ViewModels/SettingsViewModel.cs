using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;
using Mystats.App.Infrastructure;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Payments;
using Mystats.Sources.Health.Auth;
using Mystats.Sources.Health.Strava;
using Mystats.Sources.Sites.Sales;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>
/// The Settings page: a menu of sections and the section being shown. A switch or a choice from a list applies at once; what
/// is typed (the sites, the Item IDs, the login port) waits for "Salvar", and <see cref="HasChanges"/> shows the bar that
/// offers it. Secrets are saved one by one, straight to the vault.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    // From how many sites the list offers a search.
    private const int SearchFrom = 9;
    private const string CannotWrite = "Não foi possível gravar o settings.json.";

    private static readonly Regex SiteIdPattern = new("^[a-z0-9][a-z0-9_-]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly SecretKey[] HiddenSecrets = [SecretKey.DataKey, SecretKey.GoogleRefreshToken, SecretKey.StravaRefreshToken];

    private readonly ISettingsStore _settings;
    private readonly IStartupShortcut _startup;
    private readonly IHealthAccount _health;
    private readonly IStravaAccount _strava;
    private readonly ICollectionControl _control;
    private readonly RemoteSignOut _remoteSignOut;
    private readonly ISiteKeyStore _siteKeys;
    private readonly ISalesKeyCheck _salesKeyCheck;
    private readonly SemaphoreSlim _storing = new(1, 1);
    private string _savedForm = string.Empty;
    private bool _loading;

    // Where the owner removes the app's access by hand when a revocation was not confirmed.
    private const string GoogleAccessPage = "myaccount.google.com/connections";
    private const string StravaAccessPage = "strava.com/settings/apps";

    /// <summary>Creates the page from the current settings.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        ISecretStore secrets,
        IStartupShortcut startup,
        DisplayState display,
        IHealthAccount health,
        IStravaAccount strava,
        ICollectionControl control,
        RemoteSignOut remoteSignOut,
        ISiteKeyStore siteKeys,
        ISalesKeyCheck salesKeyCheck,
        IPaymentKeyStore paymentKeys,
        IPaymentKeyCheck paymentKeyCheck)
    {
        _settings = settings;
        _startup = startup;
        _health = health;
        _strava = strava;
        _control = control;
        _remoteSignOut = remoteSignOut;
        _siteKeys = siteKeys;
        _salesKeyCheck = salesKeyCheck;
        Display = display;
        Secrets = SecretCatalog.All
            .Where(k => !HiddenSecrets.Contains(k))
            .Select(k => new SecretFieldViewModel(k, SecretLabel(k), secrets, OnSecretChanged))
            .ToList();
        PaymentSecrets =
        [
            new SecretFieldViewModel(
                "Chave de API", () => paymentKeys.Get() is null ? null : SecretSource.Vault, paymentKeys.Set, paymentKeys.Delete,
                () => OnPropertyChanged(nameof(PaymentsReady)), value => paymentKeyCheck.ProblemAsync(value)),
        ];
        Sources = SourceIds.All.Select(id => new SourceSettingRow(id, SourceLabel(id), SourceHelp(id), OnSourceChanged)).ToList();
        Sections =
        [
            new SettingsSection(SettingsArea.General, "Geral", "A janela, a privacidade e os avisos."),
            new SettingsSection(SettingsArea.Finance, "Finanças", "Saldos, faturas e gastos dos seus bancos, lidos pela Pluggy."),
            new SettingsSection(SettingsArea.Ai, "IA", "O uso dos assistentes de IA neste PC."),
            new SettingsSection(SettingsArea.Sites, "Sites", "Os sites que o painel acompanha."),
            new SettingsSection(SettingsArea.Health, "Saúde", "Sono, passos e batimentos, do Google."),
            new SettingsSection(SettingsArea.Training, "Treinos", "Corridas, pedais e outros treinos, do Strava."),
            new SettingsSection(SettingsArea.Database, "Banco de dados", "Onde os dados ficam e quem os busca."),
        ];
        _selectedSection = Sections[0];
        ShowSwitches();
        ShowForm();
        display.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DisplayState.HideValues))
            {
                OnPropertyChanged(nameof(HideValues));
            }
        };
    }

    /// <summary>Raised after a secret was saved or removed.</summary>
    public event EventHandler<SecretKey>? SecretChanged;

    /// <summary>Hide-values state.</summary>
    public DisplayState Display { get; }

    /// <summary>The menu.</summary>
    public IReadOnlyList<SettingsSection> Sections { get; }

    /// <summary>The section being shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Notice))]
    private SettingsSection _selectedSection;

    /// <summary>Why the options of a source do nothing now, above them; empty when they are in force.</summary>
    public string Notice => SelectedSection.Area switch
    {
        SettingsArea.General or SettingsArea.Database => string.Empty,
        _ when DemoMode => "O modo demonstração está ligado, então nenhuma fonte busca dados. Desligue em Geral.",
        SettingsArea.Ai => string.Empty,
        SettingsArea.Sites when RemoteCollection && SellsSomething => "Quem busca estes dados é o servidor, com as configurações dele, menos as vendas, que este PC busca.",
        SettingsArea.Finance when RemoteCollection => "Quem busca estes dados é o servidor, com as configurações dele. Neste PC vale só o pagamento das faturas pelo Asaas.",
        _ when RemoteCollection => "Quem busca estes dados é o servidor, com as configurações dele. O que você mudar aqui só vale se este PC voltar a buscar, em Banco de dados.",
        _ => string.Empty,
    };

    /// <summary>One field per secret the user manages.</summary>
    public IReadOnlyList<SecretFieldViewModel> Secrets { get; }

    /// <summary>The credentials of Pluggy.</summary>
    public IReadOnlyList<SecretFieldViewModel> PluggySecrets => SecretsOf(SecretKey.PluggyClientId, SecretKey.PluggyClientSecret);

    /// <summary>The key that pays card bills with real money. Only in the vault of this PC, so it is not one of <see cref="Secrets"/>.</summary>
    public IReadOnlyList<SecretFieldViewModel> PaymentSecrets { get; }

    /// <summary>Whether the wallet can pay.</summary>
    public bool PaymentsReady => PaymentSecrets[0].IsConfigured;

    /// <summary>The token of Cloudflare.</summary>
    public IReadOnlyList<SecretFieldViewModel> CloudflareSecrets => SecretsOf(SecretKey.CloudflareApiToken);

    /// <summary>The credentials of the Google login.</summary>
    public IReadOnlyList<SecretFieldViewModel> GoogleSecrets => SecretsOf(SecretKey.GoogleClientId, SecretKey.GoogleClientSecret);

    /// <summary>The credentials of the Strava login.</summary>
    public IReadOnlyList<SecretFieldViewModel> StravaSecrets => SecretsOf(SecretKey.StravaClientId, SecretKey.StravaClientSecret);

    /// <summary>The address of MongoDB.</summary>
    public IReadOnlyList<SecretFieldViewModel> DatabaseSecrets => SecretsOf(SecretKey.MongoConnectionString);

    /// <summary>Whether both credentials of Pluggy are configured.</summary>
    public bool PluggyReady => PluggySecrets.All(s => s.IsConfigured);

    /// <summary>Whether a bank connection is saved.</summary>
    public bool HasConnections => _settings.Current.Finance.PluggyItemIds.Count > 0;

    /// <summary>Whether the Google login has its client (the secret is not confidential, and Google may not ask for it).</summary>
    public bool GoogleReady => GoogleSecrets[0].IsConfigured;

    /// <summary>Whether both credentials of the Strava login are configured.</summary>
    public bool StravaReady => StravaSecrets.All(s => s.IsConfigured);

    /// <summary>Whether the address of MongoDB is configured.</summary>
    public bool DatabaseReady => DatabaseSecrets[0].IsConfigured;

    /// <summary>The switches of every source.</summary>
    public IReadOnlyList<SourceSettingRow> Sources { get; }

    /// <summary>The switch of the finance source.</summary>
    public SourceSettingRow FinanceSource => Source(SourceIds.Finance);

    /// <summary>The switch of the AI source.</summary>
    public SourceSettingRow AiSource => Source(SourceIds.Ai);

    /// <summary>The switch of the uptime check.</summary>
    public SourceSettingRow UptimeSource => Source(SourceIds.SitesUptime);

    /// <summary>The switch of the visits.</summary>
    public SourceSettingRow VisitsSource => Source(SourceIds.SitesAnalytics);

    /// <summary>The switch of the sales.</summary>
    public SourceSettingRow SalesSource => Source(SourceIds.SitesSales);

    /// <summary>Whether a site has a Stripe key: without one the page says nothing more about sales.</summary>
    public bool SellsSomething => Sites.Any(site => site.StripeKey is { IsConfigured: true });

    /// <summary>The switch of the health source.</summary>
    public SourceSettingRow HealthSource => Source(SourceIds.Health);

    /// <summary>The switch of the Strava source.</summary>
    public SourceSettingRow StravaSource => Source(SourceIds.Strava);

    /// <summary>The sites in the form. Change it with the commands, which keep the form's state.</summary>
    public ObservableCollection<SiteRow> Sites { get; } = [];

    /// <summary>What the search of the list of sites keeps.</summary>
    [ObservableProperty]
    private string _siteSearch = string.Empty;

    /// <summary>Whether the list is long enough to need a search.</summary>
    public bool ShowsSiteSearch => Sites.Count >= SearchFrom;

    /// <summary>Whether the list of sites is empty.</summary>
    public bool HasNoSites => Sites.Count == 0;

    /// <summary>Whether something typed was not saved yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSaveBar))]
    private bool _hasChanges;

    /// <summary>Whether the bar at the bottom is on screen: with something to save, or to tell how the last save went.</summary>
    public bool ShowsSaveBar => HasChanges || Message.Length > 0;

    /// <summary>Demonstration mode (applied at once: the app reconnects to the synthetic database).</summary>
    [ObservableProperty]
    private bool _demoMode;

    /// <summary>Remote collection: a server collects every source but AI (applied at once).</summary>
    [ObservableProperty]
    private bool _remoteCollection;

    /// <summary>Pluggy Item IDs, one per line.</summary>
    [ObservableProperty]
    private string _pluggyItemIds = string.Empty;

    /// <summary>Whether a Google login is stored (the button reads "Sair" instead of "Entrar com Google").</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInGoogleCommand))]
    [NotifyCanExecuteChangedFor(nameof(SignOutGoogleCommand))]
    private bool _healthSignedIn;

    /// <summary>Whether a login is in progress (the system browser is open).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInGoogleCommand))]
    [NotifyCanExecuteChangedFor(nameof(SignOutGoogleCommand))]
    private bool _healthBusy;

    /// <summary>The result of the last login or logout. Never carries a token, a code or a health value.</summary>
    [ObservableProperty]
    private string _healthMessage = string.Empty;

    /// <summary>Whether <see cref="HealthMessage"/> is an error.</summary>
    [ObservableProperty]
    private bool _healthMessageIsError;

    /// <summary>The mark beside <see cref="HealthMessage"/>: a spinner while the login and the first fetch run, a check once done.</summary>
    [ObservableProperty]
    private WorkMark _healthMark;

    /// <summary>Whether a Strava login is stored.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInStravaCommand))]
    [NotifyCanExecuteChangedFor(nameof(SignOutStravaCommand))]
    private bool _stravaSignedIn;

    /// <summary>Whether a Strava login is in progress.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInStravaCommand))]
    [NotifyCanExecuteChangedFor(nameof(SignOutStravaCommand))]
    private bool _stravaBusy;

    /// <summary>The result of the last Strava login or logout. Never carries a token or a code.</summary>
    [ObservableProperty]
    private string _stravaMessage = string.Empty;

    /// <summary>Whether <see cref="StravaMessage"/> is an error.</summary>
    [ObservableProperty]
    private bool _stravaMessageIsError;

    /// <summary>The mark beside <see cref="StravaMessage"/>: a spinner while the login and the first fetch run, a check once done.</summary>
    [ObservableProperty]
    private WorkMark _stravaMark;

    /// <summary>A fixed loopback port for the login redirect; empty means an ephemeral one (Desktop app clients).</summary>
    [ObservableProperty]
    private string _healthLoopbackPort = string.Empty;

    /// <summary>The nightly sleep goals to choose from; the sleep debt uses the chosen one.</summary>
    [ObservableProperty]
    private IReadOnlyList<SleepGoalChoice> _sleepGoals = [];

    /// <summary>The nightly sleep goal (applied at once).</summary>
    [ObservableProperty]
    private SleepGoalChoice? _sleepGoal;

    /// <summary>Whether closing the window hides the app in the tray (applied at once).</summary>
    [ObservableProperty]
    private bool _closeToTray = true;

    /// <summary>Whether a new alert pops a Windows notification from the tray icon (applied at once).</summary>
    [ObservableProperty]
    private bool _notificationsEnabled = true;

    /// <summary>Whether the app looks for a newer version when it opens and every 24 hours (applied at once).</summary>
    [ObservableProperty]
    private bool _updateCheckEnabled = true;

    /// <summary>Whether the app opens with Windows (applied at once).</summary>
    [ObservableProperty]
    private bool _startWithWindows;

    /// <summary>The result of the last save, or the first thing wrong with the form.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSaveBar))]
    private string _message = string.Empty;

    /// <summary>Whether <see cref="Message"/> is an error.</summary>
    [ObservableProperty]
    private bool _messageIsError;

    /// <summary>Whether values are hidden (applied at once; the eye button of the top bar does the same).</summary>
    public bool HideValues
    {
        get => Display.HideValues;
        set
        {
            if (value != Display.HideValues)
            {
                _ = Display.SetAsync(value);
            }
        }
    }

    /// <summary>What the switch of a source says.</summary>
    public static string SourceLabel(string sourceId) => sourceId switch
    {
        SourceIds.Ai => "Acompanhar o uso de IA",
        SourceIds.Finance => "Buscar finanças",
        SourceIds.SitesAnalytics => "Contar visitas",
        SourceIds.SitesUptime => "Verificar se os sites estão no ar",
        SourceIds.SitesSales => "Buscar vendas",
        SourceIds.Health => "Buscar dados de saúde",
        SourceIds.Strava => "Buscar treinos",
        _ => sourceId,
    };

    /// <summary>What a source brings, under its switch.</summary>
    public static string SourceHelp(string sourceId) => sourceId switch
    {
        SourceIds.Ai => "Tokens, custo e limites de cada assistente. Não precisa de senha nem de login aqui.",
        SourceIds.Finance => "Contas, cartões, faturas e investimentos. A leitura não movimenta dinheiro.",
        SourceIds.SitesAnalytics => "Visitas por dia, lidas da Cloudflare.",
        SourceIds.SitesUptime => "Abre cada site, mede o tempo de resposta e vê quando o certificado vence.",
        SourceIds.SitesSales => "Faturamento e lucro líquido dos sites com chave da Stripe.",
        SourceIds.Health => "Sono, passos, batimentos e outros sinais do seu relógio.",
        SourceIds.Strava => "Aparecem na página Saúde.",
        _ => string.Empty,
    };

    /// <summary>The name of a secret inside the section of its service.</summary>
    public static string SecretLabel(SecretKey key) => key switch
    {
        SecretKey.MongoConnectionString => "Endereço",
        SecretKey.PluggyClientId or SecretKey.GoogleClientId or SecretKey.StravaClientId => "Client ID",
        SecretKey.PluggyClientSecret or SecretKey.GoogleClientSecret or SecretKey.StravaClientSecret => "Client Secret",
        SecretKey.CloudflareApiToken => "Token",
        _ => key.ToString(),
    };

    /// <summary>Shows a section.</summary>
    public void Show(SettingsArea area) => SelectedSection = Sections.First(section => section.Area == area);

    partial void OnSelectedSectionChanged(SettingsSection? oldValue, SettingsSection newValue)
    {
        // Ctrl + click clears the selection of a list; the page always shows a section.
        if (newValue is null)
        {
            SelectedSection = oldValue ?? Sections[0];
            return;
        }

        if (!HasChanges)
        {
            Tell(string.Empty);
        }
    }

    /// <summary>Puts the form back to what is saved, giving up what was typed.</summary>
    [RelayCommand]
    private void Discard()
    {
        ShowForm();
        Tell(string.Empty);
    }

    // What applies at once: the switches and the choices.
    private void ShowSwitches()
    {
        _loading = true;
        try
        {
            MystatsSettings current = _settings.Current;
            DemoMode = current.DemoMode;
            CloseToTray = current.CloseToTray;
            RemoteCollection = current.Collection.Mode == CollectionMode.Remote;
            NotificationsEnabled = current.Alerts.NotificationsEnabled;
            UpdateCheckEnabled = current.Updates.CheckEnabled;
            StartWithWindows = _startup.IsOn;
            int goal = current.Health.EffectiveSleepGoalMinutes;
            SleepGoals = SleepGoalChoices(goal);
            SleepGoal = SleepGoals.First(choice => choice.Minutes == goal);
            foreach (SourceSettingRow source in Sources)
            {
                source.Show(current.GetSource(source.Id));
            }
        }
        finally
        {
            _loading = false;
        }
    }

    // What is typed and waits for Save.
    private void ShowForm()
    {
        _loading = true;
        try
        {
            MystatsSettings current = _settings.Current;
            PluggyItemIds = string.Join(Environment.NewLine, current.Finance.PluggyItemIds);
            HealthLoopbackPort = current.Health.LoopbackPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            HealthSignedIn = _health.IsSignedIn;
            StravaSignedIn = _strava.IsSignedIn;

            foreach (SiteRow row in Sites)
            {
                row.PropertyChanged -= OnSitePropertyChanged;
            }

            Sites.Clear();
            foreach (SiteSettings site in current.Sites)
            {
                var row = new SiteRow
                {
                    Id = site.Id,
                    Name = site.Name,
                    Url = site.Url,
                    ZoneId = site.CloudflareZoneId ?? string.Empty,
                    WebAnalyticsTag = site.WebAnalyticsSiteTag ?? string.Empty,
                    AccountId = site.CloudflareAccountId ?? string.Empty,
                    StripeKey = StripeKeyOf(site.Id),
                };
                row.PropertyChanged += OnSitePropertyChanged;
                Sites.Add(row);
            }

            FilterSites();
        }
        finally
        {
            _loading = false;
        }

        _savedForm = FormText();
        HasChanges = false;
        OnSiteCountChanged();
        RefreshSections();
    }

    private SecretFieldViewModel StripeKeyOf(string siteId) => new(
        "Chave restrita",
        () => _siteKeys.Get(siteId) is null ? null : SecretSource.Vault,
        value => _siteKeys.Set(siteId, value),
        () => _siteKeys.Delete(siteId),
        () =>
        {
            RefreshSections();
            _ = _control.RefreshNowAsync(SourceIds.SitesSales);
        },
        value => _salesKeyCheck.ProblemAsync(value));

    // Everything typed, as one text: the form has changes when it differs from the text of what is saved.
    private string FormText() => string.Join('\u001f',
    [
        .. ItemIds(),
        "port", HealthLoopbackPort.Trim(),
        .. Sites.Where(site => !site.IsBlank).SelectMany(site => new[]
        {
            "site", site.Id.Trim(), site.Name.Trim(), site.Url.Trim(), site.ZoneId.Trim(), site.WebAnalyticsTag.Trim(), site.AccountId.Trim(),
        }),
    ]);

    private void OnFormChanged()
    {
        if (_loading)
        {
            return;
        }

        HasChanges = FormText() != _savedForm;
        Tell(string.Empty);
    }

    private void Tell(string message, bool isError = false)
    {
        Message = message;
        MessageIsError = isError;
    }

    partial void OnPluggyItemIdsChanged(string value) => OnFormChanged();

    partial void OnHealthLoopbackPortChanged(string value) => OnFormChanged();

    private void OnSitePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SiteRow.Id) or nameof(SiteRow.Name) or nameof(SiteRow.Url)
            or nameof(SiteRow.ZoneId) or nameof(SiteRow.WebAnalyticsTag) or nameof(SiteRow.AccountId))
        {
            ((SiteRow)sender!).Error = string.Empty;
            OnFormChanged();
        }
    }

    // How each section stands, in the menu.
    private void RefreshSections()
    {
        foreach (SettingsSection section in Sections)
        {
            (section.State, section.StateTone) = section.Area switch
            {
                SettingsArea.Finance => SourceState(FinanceSource, !PluggyReady ? "falta a credencial" : !HasConnections ? "falta a conexão" : null),
                SettingsArea.Ai => SourceState(AiSource, null),
                SettingsArea.Sites => _settings.Current.Sites.Count switch
                {
                    0 => ("nenhum site", Tone.Neutral),
                    1 => ("1 site", Tone.Neutral),
                    int count => ($"{count} sites", Tone.Neutral),
                },
                SettingsArea.Health => SourceState(HealthSource, HealthSignedIn ? null : GoogleReady ? "falta entrar" : "falta a credencial"),
                SettingsArea.Training => SourceState(StravaSource, StravaSignedIn ? null : StravaReady ? "falta entrar" : "falta a credencial"),
                SettingsArea.Database => DatabaseReady ? ("pronto", Tone.Neutral) : ("falta o endereço", Tone.Warning),
                _ => DemoMode ? ("modo demonstração", Tone.Accent) : ("janela e avisos", Tone.Neutral),
            };
        }

        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(PluggyReady));
        OnPropertyChanged(nameof(HasConnections));
        OnPropertyChanged(nameof(GoogleReady));
        OnPropertyChanged(nameof(StravaReady));
        OnPropertyChanged(nameof(DatabaseReady));
        OnPropertyChanged(nameof(SellsSomething));
    }

    // In remote mode the server has its own switches, credentials and logins, so what this PC has or lacks says nothing.
    private (string State, Tone Tone) SourceState(SourceSettingRow source, string? missing) =>
        RemoteCollection && source.Id != SourceIds.Ai ? ("no servidor", Tone.Neutral)
        : !source.Enabled ? ("desligado", Tone.Neutral)
        : missing is not null ? (missing, Tone.Warning)
        : ("pronto", Tone.Neutral);

    private static IReadOnlyList<SleepGoalChoice> SleepGoalChoices(int current) =>
        Enumerable.Range(0, 17).Select(step => 240 + (step * 30)).Append(current).Distinct().Order()
            .Select(minutes => new SleepGoalChoice(minutes, SourceSettingRow.Words(TimeSpan.FromMinutes(minutes))))
            .ToList();

    private SourceSettingRow Source(string id) => Sources.First(source => source.Id == id);

    private IReadOnlyList<SecretFieldViewModel> SecretsOf(params SecretKey[] keys) => keys.Select(key => Secrets.First(s => s.Key == key)).ToList();

    partial void OnHealthSignedInChanged(bool value) => RefreshSections();

    partial void OnStravaSignedInChanged(bool value) => RefreshSections();

    /// <summary>
    /// Opens the system browser on Google's consent page and waits for the return (the listener is open only meanwhile).
    /// On success the refresh token is in the vault and the health source runs at once.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInGoogleAsync()
    {
        HealthBusy = true;
        HealthMessage = "Aguardando o login no navegador…";
        HealthMessageIsError = false;
        HealthMark = WorkMark.Working;
        try
        {
            HealthSignInResult result = await _health.SignInAsync();
            HealthSignedIn = _health.IsSignedIn;
            StravaSignedIn = _strava.IsSignedIn;
            HealthMessage = result.Message;
            HealthMessageIsError = !result.Succeeded;
            if (result.Succeeded)
            {
                HealthMessage = "Login concluído. Buscando o histórico dos últimos 90 dias…";
                await _control.RefreshNowAsync(SourceIds.Health);
                HealthMessage = "Login concluído.";
                HealthMark = WorkMark.Done;
            }
        }
        finally
        {
            // A failed or interrupted login leaves no mark: the message says what happened.
            if (HealthMark == WorkMark.Working)
            {
                HealthMark = WorkMark.None;
            }

            HealthBusy = false;
        }
    }

    private bool CanSignIn() => !HealthBusy && !HealthSignedIn;

    /// <summary>
    /// Forgets the Google login and asks Google to revoke it. In remote collection mode the server, which holds the token
    /// in use, does it first (<see cref="RemoteSignOut"/>); the message says only what was confirmed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSignOut))]
    private async Task SignOutGoogleAsync()
    {
        HealthBusy = true;
        HealthMessageIsError = false;
        try
        {
            (string message, bool isError) = await SignOutEverywhereAsync(
                SourceIds.Health, "Google", GoogleAccessPage, _health.SignOutAsync, progress =>
                {
                    HealthMark = WorkMark.Working;
                    HealthMessage = progress;
                });
            HealthSignedIn = _health.IsSignedIn;
            StravaSignedIn = _strava.IsSignedIn;
            HealthMark = WorkMark.None;
            HealthMessage = message;
            HealthMessageIsError = isError;
            await _control.RefreshNowAsync(SourceIds.Health);
        }
        finally
        {
            HealthMark = WorkMark.None;
            HealthBusy = false;
        }
    }

    private bool CanSignOut() => !HealthBusy && HealthSignedIn;

    /// <summary>Opens the system browser on Strava's authorization page and waits for the return.</summary>
    [RelayCommand(CanExecute = nameof(CanSignInStrava))]
    private async Task SignInStravaAsync()
    {
        StravaBusy = true;
        StravaMessage = "Aguardando o login no navegador…";
        StravaMessageIsError = false;
        StravaMark = WorkMark.Working;
        try
        {
            HealthSignInResult result = await _strava.SignInAsync();
            StravaSignedIn = _strava.IsSignedIn;
            StravaMessage = result.Message;
            StravaMessageIsError = !result.Succeeded;
            if (result.Succeeded)
            {
                StravaMessage = "Login concluído. Buscando os treinos (o histórico completo chega aos poucos)…";
                await _control.RefreshNowAsync(SourceIds.Strava);
                StravaMessage = "Login concluído.";
                StravaMark = WorkMark.Done;
            }
        }
        finally
        {
            // A failed or interrupted login leaves no mark: the message says what happened.
            if (StravaMark == WorkMark.Working)
            {
                StravaMark = WorkMark.None;
            }

            StravaBusy = false;
        }
    }

    private bool CanSignInStrava() => !StravaBusy && !StravaSignedIn;

    /// <summary>
    /// Forgets the Strava login and revokes the app's access on Strava. In remote collection mode the server, which holds
    /// the token in use (Strava rotates it there), does it first; the message says only what was confirmed.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSignOutStrava))]
    private async Task SignOutStravaAsync()
    {
        StravaBusy = true;
        StravaMessageIsError = false;
        try
        {
            (string message, bool isError) = await SignOutEverywhereAsync(
                SourceIds.Strava, "Strava", StravaAccessPage, _strava.SignOutAsync, progress =>
                {
                    StravaMark = WorkMark.Working;
                    StravaMessage = progress;
                });
            StravaSignedIn = _strava.IsSignedIn;
            StravaMark = WorkMark.None;
            StravaMessage = message;
            StravaMessageIsError = isError;
            await _control.RefreshNowAsync(SourceIds.Strava);
        }
        finally
        {
            StravaMark = WorkMark.None;
            StravaBusy = false;
        }
    }

    private bool CanSignOutStrava() => !StravaBusy && StravaSignedIn;

    /// <summary>What the server did with a sign-out, as the page tells it.</summary>
    internal enum ServerSignOut
    {
        /// <summary>Local collection: the server is not involved.</summary>
        NotAsked,

        /// <summary>The server's login is gone (deleted, or there was none).</summary>
        Gone,

        /// <summary>The server tried and the login is still stored there.</summary>
        Failed,

        /// <summary>The database of the server could not be reached.</summary>
        Unreachable,

        /// <summary>The server did not answer in time; the request stays.</summary>
        NoAnswer,
    }

    // In remote collection mode the server signs out first (it holds the token in use), then this PC forgets its copy. The
    // access counts as revoked when the provider confirmed it to either.
    private async Task<(string Message, bool IsError)> SignOutEverywhereAsync(
        string source, string provider, string accessPage, Func<CancellationToken, Task<bool>> signOutHere, Action<string> progress)
    {
        ServerSignOut server = ServerSignOut.NotAsked;
        bool revokedByServer = false;
        if (_settings.Current.Collection.Mode == CollectionMode.Remote)
        {
            progress($"Pedindo ao servidor para sair da conta do {provider}…");
            try
            {
                SignOutOutcome outcome = await _remoteSignOut.RunAsync(source);
                revokedByServer = outcome == SignOutOutcome.Revoked;
                server = outcome switch
                {
                    SignOutOutcome.Revoked or SignOutOutcome.Deleted or SignOutOutcome.NothingStored => ServerSignOut.Gone,
                    SignOutOutcome.Failed => ServerSignOut.Failed,
                    _ => ServerSignOut.NoAnswer,
                };
            }
            catch (Exception ex) when (DatabaseFailure.IsUnreachable(ex))
            {
                server = ServerSignOut.Unreachable;
            }
        }

        bool revokedHere = await signOutHere(CancellationToken.None);
        return SignOutMessage(provider, accessPage, server, revokedByServer || revokedHere);
    }

    /// <summary>The message after a sign-out: what was confirmed, and what to do when something was not.</summary>
    internal static (string Message, bool IsError) SignOutMessage(string provider, string accessPage, ServerSignOut server, bool revoked)
    {
        string kept = "Os dados já coletados continuam no painel.";
        string byHand = $"Para garantir, remova o acesso do Mystats em {accessPage}.";
        return (server, revoked) switch
        {
            (ServerSignOut.NotAsked, true) => ($"Você saiu da conta do {provider} e o acesso foi revogado. {kept}", false),
            (ServerSignOut.NotAsked, false) => ($"Você saiu da conta do {provider} neste PC, mas o {provider} não confirmou a revogação. {byHand}", true),
            (ServerSignOut.Gone, true) => ($"Você saiu da conta do {provider} no servidor e neste PC, e o acesso foi revogado. {kept}", false),
            (ServerSignOut.Gone, false) => ($"O servidor e este PC apagaram o login do {provider}, mas o {provider} não confirmou a revogação. {byHand}", true),
            (_, true) => ($"O acesso ao {provider} foi revogado e você saiu neste PC, então a coleta no servidor para. {ServerProblem(server)} {kept}", false),
            (_, false) => ($"{ServerProblem(server)} A coleta no servidor pode continuar. {byHand}", true),
        };
    }

    private static string ServerProblem(ServerSignOut server) => server switch
    {
        ServerSignOut.Failed => "O servidor não conseguiu apagar o login dele.",
        ServerSignOut.Unreachable => "Não foi possível falar com o banco do servidor.",
        _ => "O servidor não respondeu a tempo; o pedido continua e ele sai quando puder.",
    };

    /// <summary>Adds a site at the top of the list, with its form open.</summary>
    [RelayCommand]
    private void AddSite()
    {
        SiteSearch = string.Empty;
        var row = new SiteRow
        {
            IsNew = true,

            // The sites of one owner are usually in the same Cloudflare account.
            AccountId = Sites.FirstOrDefault(site => site.AccountId.Trim().Length > 0)?.AccountId ?? string.Empty,
        };
        row.PropertyChanged += OnSitePropertyChanged;
        Sites.Insert(0, row);
        OnSiteCountChanged();
        OpenSite(row);
    }

    /// <summary>Opens the form of a site, or closes it; what was typed stays.</summary>
    [RelayCommand]
    private void EditSite(SiteRow? site)
    {
        if (site is { IsEditing: true })
        {
            site.IsEditing = false;
        }
        else if (site is not null)
        {
            OpenSite(site);
        }
    }

    private void OpenSite(SiteRow site)
    {
        foreach (SiteRow other in Sites)
        {
            other.IsEditing = ReferenceEquals(other, site);
        }

        site.IsShown = true;
        site.ShowsSales |= site.StripeKey is { IsConfigured: true };
        site.ShowsVisits |= new[] { site.ZoneId, site.WebAnalyticsTag }.Any(text => !string.IsNullOrWhiteSpace(text));
    }

    /// <summary>Takes a site out of the list; it only leaves the panel after "Salvar".</summary>
    [RelayCommand]
    private void RemoveSite(SiteRow? site)
    {
        if (site is not null && Sites.Remove(site))
        {
            site.PropertyChanged -= OnSitePropertyChanged;
            OnSiteCountChanged();
            OnFormChanged();
        }
    }

    private void OnSiteCountChanged()
    {
        OnPropertyChanged(nameof(ShowsSiteSearch));
        OnPropertyChanged(nameof(HasNoSites));
    }

    partial void OnSiteSearchChanged(string value) => FilterSites();

    private void FilterSites()
    {
        string search = SiteSearch.Trim();
        foreach (SiteRow site in Sites)
        {
            site.IsShown = search.Length == 0 || site.IsNew
                || SitesViewModel.Matches(site.Name, search) || SitesViewModel.Matches(site.Address, search);
        }
    }

    /// <summary>Checks what was typed and saves it to <c>settings.json</c>.</summary>
    [RelayCommand]
    private async Task SaveAsync()
    {
        if (ReadForm(out Func<MystatsSettings, MystatsSettings>? change) is { } problem)
        {
            Show(problem.Area);
            if (problem.Site is { } site)
            {
                OpenSite(site);
                site.Error = problem.Text;
            }

            Tell(problem.Site is null ? problem.Text : $"Falta corrigir o site \"{problem.Site.Heading}\".", isError: true);
            return;
        }

        string[] before = _settings.Current.Sites.Select(site => site.Id).ToArray();
        if (!await StoreAsync(change!))
        {
            Tell(CannotWrite, isError: true);
            return;
        }

        bool forgotten = ForgetKeys(before.Except(_settings.Current.Sites.Select(site => site.Id), StringComparer.Ordinal));
        ShowForm();
        Tell(forgotten ? "Alterações salvas." : "Alterações salvas, mas a chave da Stripe do site removido continua no cofre do Windows.", isError: !forgotten);
    }

    // A site that leaves the panel does not leave its Stripe key behind.
    private bool ForgetKeys(IEnumerable<string> sites)
    {
        try
        {
            foreach (string site in sites.Where(id => id.Length > 0))
            {
                _siteKeys.Delete(site);
            }

            return true;
        }
        catch (MystatsConfigurationException)
        {
            return false;
        }
    }

    // One write at a time, each over what the one before left.
    private async Task<bool> StoreAsync(Func<MystatsSettings, MystatsSettings> change)
    {
        await _storing.WaitAsync();
        try
        {
            await _settings.SaveAsync(change(_settings.Current));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            _storing.Release();
        }
    }

    // A switch that could not be saved goes back, so the page never shows what is not in force.
    private async Task ApplyAsync(Func<MystatsSettings, MystatsSettings> change)
    {
        if (await StoreAsync(change))
        {
            RefreshSections();
            return;
        }

        ShowSwitches();
        RefreshSections();
        Tell(CannotWrite, isError: true);
    }

    private void OnSourceChanged(SourceSettingRow source) =>
        _ = ApplyAsync(settings => settings.WithSource(source.Id, new SourceSettings { Enabled = source.Enabled, Interval = source.Interval?.Value }));

    partial void OnDemoModeChanged(bool value)
    {
        if (!_loading && _settings.Current.DemoMode != value)
        {
            _ = ApplyAsync(settings => settings with { DemoMode = value });
        }
    }

    partial void OnSleepGoalChanged(SleepGoalChoice? value)
    {
        if (!_loading && value is not null && _settings.Current.Health.EffectiveSleepGoalMinutes != value.Minutes)
        {
            _ = ApplyAsync(settings => settings with { Health = settings.Health with { SleepGoalMinutes = value.Minutes } });
        }
    }

    partial void OnCloseToTrayChanged(bool value)
    {
        if (_loading || _settings.Current.CloseToTray == value)
        {
            return;
        }

        _ = ApplyAsync(settings => settings with { CloseToTray = value });
    }

    partial void OnRemoteCollectionChanged(bool value)
    {
        CollectionMode mode = value ? CollectionMode.Remote : CollectionMode.Local;
        if (_loading || _settings.Current.Collection.Mode == mode)
        {
            return;
        }

        _ = ApplyAsync(settings => settings with { Collection = settings.Collection with { Mode = mode } });
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        if (_loading || _settings.Current.Alerts.NotificationsEnabled == value)
        {
            return;
        }

        _ = ApplyAsync(settings => settings with { Alerts = settings.Alerts with { NotificationsEnabled = value } });
    }

    partial void OnUpdateCheckEnabledChanged(bool value)
    {
        if (_loading || _settings.Current.Updates.CheckEnabled == value)
        {
            return;
        }

        _ = ApplyAsync(settings => settings with { Updates = new UpdateSettings { CheckEnabled = value } });
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (!_loading)
        {
            _startup.IsOn = value;
        }
    }

    private void OnSecretChanged(SecretKey key)
    {
        RefreshSections();
        SecretChanged?.Invoke(this, key);
    }

    private string[] ItemIds() => PluggyItemIds
        .Split(['\r', '\n', ',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Distinct(StringComparer.Ordinal)
        .ToArray();

    // Something typed that cannot be saved, and where it is.
    private sealed record Problem(SettingsArea Area, string Text, SiteRow? Site = null);

    // Reads what was typed: the change to save, or the first problem.
    private Problem? ReadForm(out Func<MystatsSettings, MystatsSettings>? change)
    {
        change = null;
        var sites = new List<SiteSettings>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (SiteRow row in Sites.Where(site => !site.IsBlank).OrderBy(site => site.IsNew))
        {
            // Two new sites with the same name: the second suggested id gets a number.
            string id = row.Id.Trim();
            for (int number = 2; row.IsNew && !row.IdWasTyped && ids.Contains(id); number++)
            {
                id = $"{SiteRow.SuggestId(row.Id)}-{number}";
            }

            string url = SiteRow.CompleteUrl(row.Url);
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme is not ("http" or "https"))
            {
                return new Problem(SettingsArea.Sites, "O endereço precisa ser como exemplo.com.br ou https://exemplo.com.br.", row);
            }

            if (!SiteIdPattern.IsMatch(id))
            {
                return new Problem(SettingsArea.Sites, "O identificador usa só letras minúsculas, números, hífen e sublinhado, como \"meu-site\".", row);
            }

            if (!ids.Add(id))
            {
                return new Problem(SettingsArea.Sites, $"Outro site já usa o identificador \"{id}\".", row);
            }

            string name = row.Name.Trim();
            string zone = row.ZoneId.Trim();
            string tag = row.WebAnalyticsTag.Trim();
            string account = tag.Length > 0 || !row.IsNew ? row.AccountId.Trim() : string.Empty;
            sites.Add(new SiteSettings
            {
                Id = id,
                Name = name.Length > 0 ? name : row.IdWasTyped ? id : uri.Host,
                Url = url,
                CloudflareZoneId = zone.Length > 0 ? zone : null,
                WebAnalyticsSiteTag = tag.Length > 0 ? tag : null,
                CloudflareAccountId = account.Length > 0 ? account : null,
            });
        }

        int? loopbackPort = null;
        string portText = HealthLoopbackPort.Trim();
        if (portText.Length > 0)
        {
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1024 or > 65535)
            {
                return new Problem(SettingsArea.Health, "A porta do login precisa ser um número entre 1024 e 65535, ou ficar vazia.");
            }

            loopbackPort = port;
        }

        string[] itemIds = ItemIds();
        change = settings => settings with
        {
            Sites = sites,
            Finance = settings.Finance with { PluggyItemIds = itemIds },
            Health = settings.Health with { LoopbackPort = loopbackPort },
        };
        return null;
    }
}
