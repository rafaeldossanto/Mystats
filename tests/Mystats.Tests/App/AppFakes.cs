using Mystats.App.Infrastructure;
using Mystats.App.ViewModels;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Overview;
using Mystats.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Mystats.Tests.App;

internal sealed class SyncDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

internal sealed class FakeCollectionControl : ICollectionControl
{
    public event EventHandler<SourceStatus>? StatusChanged;

    public List<SourceStatus> Statuses { get; } = [];

    public List<string?> Refreshed { get; } = [];

    public bool Started { get; private set; }

    public bool Stopped { get; private set; }

    public IReadOnlyList<SourceStatus> GetStatuses() => Statuses;

    public void StartOnce() => Started = true;

    public Task RefreshNowAsync(string? sourceId, CancellationToken cancellationToken = default)
    {
        Refreshed.Add(sourceId);
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        Stopped = true;
        return Task.CompletedTask;
    }

    public void Raise(SourceStatus status) => StatusChanged?.Invoke(this, status);
}

internal sealed class FakeConnector : IDatabaseConnector
{
    public ConnectionOutcome Outcome { get; set; } = ConnectionOutcome.Connected;

    public List<bool> Calls { get; } = [];

    public Task<ConnectionOutcome> ConnectAsync(bool demoMode, CancellationToken cancellationToken = default)
    {
        Calls.Add(demoMode);
        return Task.FromResult(Outcome);
    }
}

internal sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    public bool TrySetText(string text)
    {
        Text = text;
        return true;
    }
}

internal sealed class FakeAlertSink : IAlertSink
{
    public int Count { get; private set; } = -1;

    public List<(string Title, string Text)> Notifications { get; } = [];

    public void SetAlertCount(int count) => Count = count;

    public void Notify(string title, string text) => Notifications.Add((title, text));
}

internal sealed class FakeStartup : IStartupShortcut
{
    public bool IsOn { get; set; }
}

internal sealed class FakeHealthAccount : Mystats.Sources.Health.Auth.IHealthAccount
{
    public bool IsSignedIn { get; set; }

    public int SignIns { get; private set; }

    public int SignOuts { get; private set; }

    public Mystats.Sources.Health.Auth.HealthSignInResult Result { get; set; } = new(true, "Login com o Google concluído.");

    /// <summary>Whether the provider confirms the revocation at sign-out.</summary>
    public bool Revokes { get; set; } = true;

    public Task<Mystats.Sources.Health.Auth.HealthSignInResult> SignInAsync(CancellationToken cancellationToken = default)
    {
        SignIns++;
        IsSignedIn = Result.Succeeded;
        return Task.FromResult(Result);
    }

    public Task<bool> SignOutAsync(CancellationToken cancellationToken = default)
    {
        SignOuts++;
        bool had = IsSignedIn;
        IsSignedIn = false;
        return Task.FromResult(had && Revokes);
    }
}

internal sealed class FakeStravaAccount : Mystats.Sources.Health.Strava.IStravaAccount
{
    public bool IsSignedIn { get; set; }

    public int SignIns { get; private set; }

    public int SignOuts { get; private set; }

    public Mystats.Sources.Health.Auth.HealthSignInResult Result { get; set; } = new(true, "Login com o Strava concluído.");

    /// <summary>Whether the provider confirms the revocation at sign-out.</summary>
    public bool Revokes { get; set; } = true;

    public Task<Mystats.Sources.Health.Auth.HealthSignInResult> SignInAsync(CancellationToken cancellationToken = default)
    {
        SignIns++;
        IsSignedIn = Result.Succeeded;
        return Task.FromResult(Result);
    }

    public Task<bool> SignOutAsync(CancellationToken cancellationToken = default)
    {
        SignOuts++;
        bool had = IsSignedIn;
        IsSignedIn = false;
        return Task.FromResult(had && Revokes);
    }
}

internal sealed class FakeQuery<T>(T value) : IFinanceOverviewQuery, IAiOverviewQuery, ISitesOverviewQuery, IHealthOverviewQuery
    where T : class
{
    public T Value { get; set; } = value;

    public Exception? Failure { get; set; }

    public int Calls { get; private set; }

    private Task<TResult> Get<TResult>()
    {
        Calls++;
        if (Failure is not null)
        {
            return Task.FromException<TResult>(Failure);
        }

        return Task.FromResult((TResult)(object)Value);
    }

    Task<FinanceOverview> IFinanceOverviewQuery.GetAsync(CancellationToken cancellationToken) => Get<FinanceOverview>();

    Task<AiOverview> IAiOverviewQuery.GetAsync(CancellationToken cancellationToken) => Get<AiOverview>();

    Task<SitesOverview> ISitesOverviewQuery.GetAsync(CancellationToken cancellationToken) => Get<SitesOverview>();

    Task<HealthOverview> IHealthOverviewQuery.GetAsync(CancellationToken cancellationToken) => Get<HealthOverview>();
}

/// <summary>The rules about payees, in memory.</summary>
internal sealed class FakePayeeRuleEditor : IPayeeRuleEditor
{
    public List<PayeeRule> Rules { get; } = [];

    public IReadOnlyList<PayeeOption> Payees { get; set; } = [];

    public Exception? Failure { get; set; }

    public int Reads { get; private set; }

    public Task<PayeeRuleBook> GetAsync(CancellationToken cancellationToken = default)
    {
        Reads++;
        return Failure is null ? Task.FromResult(new PayeeRuleBook([.. Rules], Payees)) : Task.FromException<PayeeRuleBook>(Failure);
    }

    public Task SaveAsync(PayeeRule rule, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Rules.RemoveAll(r => r.Key == rule.Key);
        if (rule.Category is not null || rule.Annual)
        {
            Rules.Add(rule);
        }

        return Task.CompletedTask;
    }

    public Task<bool> RemoveAsync(string payee, CancellationToken cancellationToken = default) =>
        Failure is null ? Task.FromResult(Rules.RemoveAll(r => r.Key == Core.Overview.Payees.Key(payee)) > 0) : Task.FromException<bool>(Failure);
}

/// <summary>The sales of the sites: none until a test gives some.</summary>
internal sealed class FakeSales(params SiteSales[] sites) : ISalesOverviewQuery
{
    public SalesOverview Value { get; set; } = new(sites);

    /// <summary>A site that sold something in the last days before the <see cref="Harness"/> clock.</summary>
    public static SiteSales Of(string site, decimal gross, decimal refunds, decimal fees, int count, string currency = "BRL")
    {
        var total = new SalesTotal(gross, refunds, fees, gross - refunds - fees, count);
        return new SiteSales(site, currency, total, total,
            [new DailyPoint<decimal>("2026-12-01", 0), new DailyPoint<decimal>("2026-12-02", total.Net)]);
    }

    public Task<SalesOverview> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Value);
}

/// <summary>A Stripe that accepts every key, or says what is wrong with it.</summary>
internal sealed class FakeSalesKeyCheck : Mystats.Sources.Sites.Sales.ISalesKeyCheck
{
    public string? Problem { get; set; }

    public Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(Problem);
}

/// <summary>An Asaas that accepts every key, or says what is wrong with it.</summary>
internal sealed class FakePaymentKeyCheck : Mystats.Core.Payments.IPaymentKeyCheck
{
    public string? Problem { get; set; }

    public Task<string?> ProblemAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(Problem);
}

/// <summary>The sign-out requests of remote mode, with a "server" that answers at once (or never, or cannot be reached).</summary>
internal sealed class FakeSignOutRequestStore : ISignOutRequestStore
{
    private readonly Dictionary<string, SignOutRequest> _requests = new(StringComparer.Ordinal);

    /// <summary>What the server answers as soon as a request is written; <c>null</c> never answers.</summary>
    public SignOutOutcome? Answer { get; set; } = SignOutOutcome.Revoked;

    /// <summary>Thrown when a request is written (the server's database cannot be reached).</summary>
    public Exception? Failure { get; set; }

    public List<string> Requested { get; } = [];

    public Task<string> RequestAsync(string source, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        string id = $"request-{_requests.Count + 1}";
        Requested.Add(source);
        _requests[id] = new SignOutRequest(id, source, at, Answer ?? SignOutOutcome.Pending, Answer is null ? null : at);
        return Task.FromResult(id);
    }

    public Task<SignOutRequest?> GetAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_requests.GetValueOrDefault(id));

    public Task<IReadOnlyList<SignOutRequest>> PendingAsync(int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<SignOutRequest>>(_requests.Values.Where(r => r.Outcome == SignOutOutcome.Pending).Take(limit).ToList());

    public Task CompleteAsync(string id, SignOutOutcome outcome, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        _requests[id] = _requests[id] with { Outcome = outcome, CompletedAt = at };
        return Task.CompletedTask;
    }
}

/// <summary>Wires the shared state the view models need, all in memory.</summary>
internal sealed class Harness
{
    public Harness(MystatsSettings? settings = null)
    {
        Settings = new FakeSettingsStore(settings);
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 2, 15, 0, 0, TimeSpan.Zero));
        Time.SetLocalTimeZone(TimeZoneInfo.Utc);
        Environment = new FakeEnvironment();
        Vault = new InMemorySecretVault();
        Secrets = new SecretStore(Vault, Environment);
        Control = new FakeCollectionControl();
        Hub = new SourceStatusHub(Control, Settings, new SyncDispatcher());
        Display = new DisplayState(Settings);
        Navigation = new NavigationState();
        Context = new AreaContext(Hub, Settings, Time, Display, Navigation, Control);
        SignOutRequests = new FakeSignOutRequestStore();
        RemoteSignOut = new RemoteSignOut(SignOutRequests, Time);
    }

    public FakeSignOutRequestStore SignOutRequests { get; }

    public RemoteSignOut RemoteSignOut { get; }

    public FakeSettingsStore Settings { get; }

    public FakeTimeProvider Time { get; }

    public FakeEnvironment Environment { get; }

    public InMemorySecretVault Vault { get; }

    public SecretStore Secrets { get; }

    public FakeCollectionControl Control { get; }

    public SourceStatusHub Hub { get; }

    public DisplayState Display { get; }

    public NavigationState Navigation { get; }

    public AreaContext Context { get; }
}

internal static class Samples
{
    public static FinanceOverview Finance() => new(
        DateTimeOffset.UnixEpoch,
        "2026-12-02",
        1500.5m,
        10000m,
        300m,
        11200.5m,
        [new DailyPoint<decimal>("2026-12-01", 11000m), new DailyPoint<decimal>("2026-12-02", 11200.5m)],
        new SpendingComparison(1200m, 1000m),
        [new CategorySpending("Mercado", 500m, 400m), new CategorySpending(null, 100m, 0m)],
        [new UpcomingBill("b1", "Banco Exemplo", "Cartão", "2026-12-05", "2026-11-28", 450m, 90m)],
        [new TopExpense("2026-12-01", 300m, "COMPRA EXEMPLO", "Loja Exemplo", "Mercado")])
    {
        Investments =
        [
            new InvestmentPosition("inv-2", "CDB Exemplo", "FixedIncome", "CDB", null, 9752m, null, null, null, 9500m, null, null, "2027-06-01"),
            new InvestmentPosition("inv-1", "Ação Exemplo", "Equity", "STOCK", "EXMP3", 248m, 10m, 24.8m, "2026-12-01", null, null, 21.4m, null),
        ],
        InvestmentMoves =
        [
            new InvestmentMove("inv-1", "Ação Exemplo", "EXMP3", "2026-11-05", InvestmentMoveKind.Buy, 10m, 21.4m, 214m, 4.9m),
            new InvestmentMove("inv-1", "Ação Exemplo", "EXMP3", "2026-11-20", InvestmentMoveKind.Income, null, null, 3.2m, null),
        ],
        Cards =
        [
            new CardOverview("card-late", "Banco Exemplo S.A.", "CARTÃO BANCO EXEMPLO GOLD", 5000m, 1200m, 640m, null,
                new UpcomingBill("b2", "Banco Exemplo S.A.", "Cartão", "2026-12-20", "2026-12-12", 640m, 64m)),
            new CardOverview("card-soon", "Nubank", "platinum", 3000m, 2100m, 412.5m, null,
                new UpcomingBill("b1", "Nubank", "Cartão", "2026-12-04", "2026-11-27", 412.5m, 41.25m)),
            new CardOverview("card-open", "Bradesco", "ELO MAIS", 1000m, 300m, 265.4m,
                new OpenCardBill("2026-11-28", "2026-12-28", "2027-01-08", 265.4m, 7), null),
            new CardOverview("card-empty", "Rico Investimentos", "Cartão Rico Visa Infinite", 3000m, 3000m, 0m, null, null),
        ],
        CheckingAccounts =
        [
            new CheckingAccount("acc-1", "Bradesco", 320m),
            new CheckingAccount("acc-2", "Nubank", 700.2m),
            new CheckingAccount("acc-3", "Nubank", 80m),
        ],
    };

    public static FinanceOverview EmptyFinance() => new(
        null, null, null, null, null, null, [], new SpendingComparison(0, 0), [], [], []);

    public static AiOverview Ai() => new(
        DateTimeOffset.UnixEpoch,
        new AiTotalOverview(1_200_000, [new DailyPoint<long>("2026-12-02", 1_200_000)], 5_000_000, null),
        [
            new AiProviderOverview("claude", 900_000, [new DailyPoint<long>("2026-12-02", 900_000)], 75, new DateTimeOffset(2026, 12, 2, 17, 30, 0, TimeSpan.Zero),
                30, new DateTimeOffset(2026, 12, 5, 12, 0, 0, TimeSpan.Zero), 100, 200, 300, "Plano Exemplo", 100m, "USD", null, null, 12.5m),
            new AiProviderOverview("codex", 300_000, [new DailyPoint<long>("2026-12-02", 300_000)], null, null, null, null, null, null, null, null, null, null, null, null, null),
        ]);

    public static SitesOverview Sites() => new(
        null,
        null,
        [
            new SiteOverview("a", "Site A", "https://a.example.com", new SiteCheckSummary(DateTimeOffset.UnixEpoch, true, 200, 120), 9, 99.5, 40, 200, 800, [new DailyPoint<long?>("2026-12-02", 40)]),
            new SiteOverview("b", "Site B", "https://b.example.com", new SiteCheckSummary(DateTimeOffset.UnixEpoch, false, null, null), 30, 80, null, null, null, []),
            new SiteOverview("c", "Site C", "https://c.example.com", null, null, null, 10, null, null, []),
        ]);

    public static HealthOverview Health() => new(
        DateTimeOffset.UnixEpoch,
        Enum.GetValues<HealthMetric>().Select(m => new HealthMetricOverview(
            m,
            m == HealthMetric.Steps ? 8432 : 58,
            "2026-12-02",
            m == HealthMetric.Steps ? 7000 : 57,
            56,
            [new DailyPoint<double?>("2026-12-02", 1), new DailyPoint<double?>("2026-12-01", null)])).ToList(),
        new SleepSummary("2026-12-02", 452));
}
