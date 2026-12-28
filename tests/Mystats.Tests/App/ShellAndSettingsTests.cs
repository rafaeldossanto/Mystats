using Mystats.App.Infrastructure;
using Mystats.App.ViewModels;
using Mystats.Core.Collection;
using Mystats.Core.Config;
using Mystats.Core.Overview;

namespace Mystats.Tests.App;

public class ShellViewModelTests
{
    private sealed class Rig
    {
        public Rig(MystatsSettings? settings = null, bool mongoConfigured = true)
        {
            H = new Harness(settings);
            if (mongoConfigured)
            {
                H.Environment.Set("MYSTATS_MONGO_URI", "mongodb://fake");
            }

            Connector = new FakeConnector();
            Clipboard = new FakeClipboard();
            Finance = new FakeQuery<FinanceOverview>(Samples.Finance());
            Ai = new FakeQuery<AiOverview>(Samples.Ai());
            var finance = new FinanceViewModel(Finance, new PayeeRulesViewModel(new FakePayeeRuleEditor()), H.Context);
            var ai = new AiViewModel(Ai, H.Context);
            var sites = new SitesViewModel(new FakeQuery<SitesOverview>(Samples.Sites()), new FakeSales(), H.Context);
            var health = new HealthViewModel(new FakeQuery<HealthOverview>(Samples.Health()), H.Context);
            Sink = new FakeAlertSink();
            Alerts = new AlertsViewModel(finance, ai, sites, health, H.Hub, H.Settings, H.Time, [], Sink, H.Navigation);
            SettingsPage = new SettingsViewModel(H.Settings, H.Secrets, new FakeStartup(), H.Display, new FakeHealthAccount(), new FakeStravaAccount(), H.Control, H.RemoteSignOut, new SiteKeyStore(H.Vault), new FakeSalesKeyCheck(), new PaymentKeyStore(H.Vault), new FakePaymentKeyCheck());
            var agenda = new AgendaViewModel(finance, ai, sites, H.Display, H.Time);
            var subscriptions = new SubscriptionsViewModel(new FakeSubscriptionQuery(FakeSubscriptionQuery.Sample()), H.Display, finance, H.Time);
            Shell = new ShellViewModel(
                H.Settings, H.Secrets, Connector, H.Control, H.Hub, new SyncDispatcher(), H.Time, Clipboard, H.Navigation, H.Display,
                new OverviewViewModel(finance, ai, sites, health, Alerts, H.Navigation), finance, ai, sites, health, SettingsPage,
                calendar: new CalendarViewModel(subscriptions, agenda, H.Navigation));
        }

        public Harness H { get; }

        public FakeAlertSink Sink { get; }

        public AlertsViewModel Alerts { get; }

        public FakeConnector Connector { get; }

        public FakeClipboard Clipboard { get; }

        public FakeQuery<FinanceOverview> Finance { get; }

        public FakeQuery<AiOverview> Ai { get; }

        public SettingsViewModel SettingsPage { get; }

        public ShellViewModel Shell { get; }
    }

    [Fact]
    public void The_menu_has_the_calendar_between_the_areas_and_the_settings() =>
        Assert.Equal(["Visão geral", "Finanças", "IA", "Saúde", "Calendário", "Configurações"], new Rig().Shell.NavItems.Select(n => n.Title));

    [Fact]
    public async Task The_narrow_menu_is_remembered_and_reads_nothing_again()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();
        Assert.False(rig.Shell.IsMenuNarrow);
        Assert.Equal("Minimizar a barra lateral", rig.Shell.MenuToggleText);
        int reads = rig.Finance.Calls;

        await rig.Shell.ToggleMenuCommand.ExecuteAsync(null);

        Assert.True(rig.Shell.IsMenuNarrow);
        Assert.Equal("Abrir a barra lateral", rig.Shell.MenuToggleText);
        Assert.True(rig.H.Settings.Current.NarrowMenu);
        Assert.Equal(reads, rig.Finance.Calls);

        await rig.Shell.ToggleMenuCommand.ExecuteAsync(null);
        Assert.False(rig.H.Settings.Current.NarrowMenu);
    }

    [Fact]
    public void The_menu_opens_as_it_was_left() =>
        Assert.True(new Rig(settings: new MystatsSettings { NarrowMenu = true }).Shell.IsMenuNarrow);

    [Fact]
    public void Only_an_area_has_a_state_to_show_on_its_icon()
    {
        ShellViewModel shell = new Rig().Shell;

        Assert.Equal([AppPage.Finance, AppPage.Ai, AppPage.Health], shell.NavItems.Where(n => n.Area is not null).Select(n => n.Page));
        Assert.NotNull(shell.SitesNav.Area);
    }

    [Fact]
    public void It_starts_in_the_connecting_phase() =>
        Assert.Equal(AppPhase.Connecting, new Rig().Shell.Phase);

    [Fact]
    public async Task Without_a_connection_string_it_shows_first_steps()
    {
        var rig = new Rig(mongoConfigured: false);
        await rig.Shell.StartAsync();
        Assert.Equal(AppPhase.FirstSteps, rig.Shell.Phase);
        Assert.Empty(rig.Connector.Calls);
    }

    [Fact]
    public async Task Pasting_a_connection_string_stores_it_in_the_vault_and_connects()
    {
        var rig = new Rig(mongoConfigured: false);
        await rig.Shell.StartAsync();

        rig.Shell.ConnectionString = "mongodb://" + "user:pass" + "@127.0.0.1:27017/";
        rig.Shell.StartInDemo = true;
        await rig.Shell.SaveConnectionCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, rig.Shell.ConnectionString);
        Assert.Equal(SecretSource.Vault, rig.H.Secrets.GetSource(SecretKey.MongoConnectionString));
        Assert.True(rig.H.Settings.Current.DemoMode);
        Assert.Equal(AppPhase.Ready, rig.Shell.Phase);
        Assert.Equal([true], rig.Connector.Calls);
    }

    [Fact]
    public async Task A_malformed_connection_string_is_refused_without_echoing_it()
    {
        var rig = new Rig(mongoConfigured: false);
        await rig.Shell.StartAsync();

        rig.Shell.ConnectionString = "not-a-uri-secret";
        await rig.Shell.SaveConnectionCommand.ExecuteAsync(null);

        Assert.Equal(AppPhase.FirstSteps, rig.Shell.Phase);
        Assert.DoesNotContain("secret", rig.Shell.FirstStepsError);
        Assert.False(rig.H.Secrets.IsConfigured(SecretKey.MongoConnectionString));
    }

    [Fact]
    public async Task Connected_starts_the_scheduler_and_loads_every_area()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        Assert.Equal(AppPhase.Ready, rig.Shell.Phase);
        Assert.False(rig.Shell.IsMongoDown);
        Assert.True(rig.H.Control.Started);
        Assert.Equal(1, rig.Finance.Calls);
        Assert.Equal(1, rig.Ai.Calls);
    }

    [Fact]
    public async Task An_unreachable_database_keeps_the_pages_and_shows_the_strip_until_retry_works()
    {
        var rig = new Rig();
        rig.Connector.Outcome = ConnectionOutcome.Unreachable;
        await rig.Shell.StartAsync();

        Assert.Equal(AppPhase.Ready, rig.Shell.Phase);
        Assert.True(rig.Shell.IsMongoDown);
        Assert.Equal(0, rig.Finance.Calls);

        rig.Connector.Outcome = ConnectionOutcome.Connected;
        await rig.Shell.ConnectCommand.ExecuteAsync(null);

        Assert.False(rig.Shell.IsMongoDown);
        Assert.Equal(1, rig.Finance.Calls);
    }

    [Fact]
    public async Task A_database_down_at_startup_is_tried_again_every_minute_until_it_answers()
    {
        var rig = new Rig();
        rig.Connector.Outcome = ConnectionOutcome.Unreachable;
        await rig.Shell.StartAsync();

        rig.H.Time.Advance(ShellViewModel.RefreshPeriod);
        Assert.Equal(2, rig.Connector.Calls.Count);
        Assert.True(rig.Shell.IsMongoDown);

        rig.Connector.Outcome = ConnectionOutcome.Connected;
        rig.H.Time.Advance(ShellViewModel.RefreshPeriod);

        Assert.False(rig.Shell.IsMongoDown);
        Assert.True(rig.H.Control.Started);
        Assert.Equal(1, rig.Finance.Calls);
    }

    [Fact]
    public async Task The_database_down_strip_speaks_of_docker_only_when_the_database_is_local()
    {
        var rig = new Rig();
        Assert.True(rig.Shell.IsDatabaseLocal);
        Assert.Contains("Docker", rig.Shell.MongoDownHelp);

        var changed = new List<string?>();
        rig.Shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await rig.H.Settings.SaveAsync(rig.H.Settings.Current with { Collection = new CollectionSettings { Mode = CollectionMode.Remote } }, TestContext.Current.CancellationToken);

        Assert.False(rig.Shell.IsDatabaseLocal);
        Assert.DoesNotContain("Docker", rig.Shell.MongoDownHelp);
        Assert.Contains("Tailscale", rig.Shell.MongoDownHelp);
        Assert.Contains(nameof(ShellViewModel.IsDatabaseLocal), changed);
        Assert.Contains(nameof(ShellViewModel.MongoDownHelp), changed);
    }

    [Fact]
    public async Task A_data_key_problem_blocks_the_app()
    {
        var rig = new Rig();
        rig.Connector.Outcome = ConnectionOutcome.DataKeyProblem;
        await rig.Shell.StartAsync();
        Assert.Equal(AppPhase.DataKeyBlocked, rig.Shell.Phase);
        Assert.False(rig.H.Control.Started);
    }

    [Fact]
    public async Task The_sixty_second_tick_rereads_the_areas()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        rig.H.Time.Advance(ShellViewModel.RefreshPeriod);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.True(rig.Finance.Calls >= 2);
    }

    [Fact]
    public async Task Turning_demo_mode_on_reconnects_to_the_demo_database()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        await rig.H.Settings.SaveAsync(rig.H.Settings.Current with { DemoMode = true }, TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal([false, true], rig.Connector.Calls);
    }

    [Fact]
    public async Task Saving_a_non_mongo_secret_wakes_the_sources_and_the_mongo_one_reconnects()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        SecretFieldViewModel cloudflare = rig.SettingsPage.Secrets.Single(s => s.Key == SecretKey.CloudflareApiToken);
        cloudflare.NewValue = "token-value";
        cloudflare.SaveCommand.Execute(null);
        Assert.Contains((string?)null, rig.H.Control.Refreshed);

        SecretFieldViewModel mongo = rig.SettingsPage.Secrets.Single(s => s.Key == SecretKey.MongoConnectionString);
        mongo.NewValue = "mongodb://other";
        mongo.SaveCommand.Execute(null);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(2, rig.Connector.Calls.Count);
    }

    [Fact]
    public async Task Selecting_a_nav_item_changes_the_page_and_back()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        rig.Shell.SelectedNav = rig.Shell.NavItems.Single(n => n.Page == AppPage.Ai);
        Assert.Equal(AppPage.Ai, rig.H.Navigation.Current);
        Assert.IsType<AiViewModel>(rig.Shell.CurrentContent);

        rig.H.Navigation.GoTo(AppPage.Settings);
        Assert.Equal(AppPage.Settings, rig.Shell.SelectedNav.Page);
        Assert.IsType<SettingsViewModel>(rig.Shell.CurrentContent);

        rig.Shell.OpenSitesCommand.Execute(null);
        ((SitesViewModel)rig.Shell.CurrentContent).OpenSettingsCommand.Execute(null);
        Assert.Equal(AppPage.Settings, rig.Shell.SelectedNav.Page);
        Assert.Equal(SettingsArea.Sites, rig.SettingsPage.SelectedSection.Area);
    }

    [Fact]
    public async Task Sites_is_a_space_of_its_own_and_leaving_it_goes_back_to_the_page_before()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();
        Assert.DoesNotContain(rig.Shell.NavItems, n => n.Page == AppPage.Sites);
        rig.Shell.SelectedPanelNav = rig.Shell.NavItems.Single(n => n.Page == AppPage.Health);

        rig.Shell.OpenSitesCommand.Execute(null);

        Assert.True(rig.Shell.IsSitesPage);
        Assert.Equal(AppPage.Sites, rig.H.Navigation.Current);
        Assert.IsType<SitesViewModel>(rig.Shell.CurrentContent);
        Assert.Null(rig.Shell.SelectedPanelNav);

        // The pill navigation writes null when it loses its selection: the space stays open.
        rig.Shell.SelectedPanelNav = null;
        Assert.True(rig.Shell.IsSitesPage);

        rig.Shell.BackToPanelCommand.Execute(null);

        Assert.False(rig.Shell.IsSitesPage);
        Assert.Equal(AppPage.Health, rig.H.Navigation.Current);
        Assert.Equal(AppPage.Health, rig.Shell.SelectedPanelNav?.Page);
    }

    [Fact]
    public async Task A_link_from_another_page_opens_the_sites_space_too()
    {
        var rig = new Rig();
        await rig.Shell.StartAsync();

        rig.H.Navigation.GoTo(AppPage.Sites);
        Assert.True(rig.Shell.IsSitesPage);

        rig.H.Navigation.GoTo(AppPage.Settings);
        Assert.False(rig.Shell.IsSitesPage);
        Assert.Equal(AppPage.Settings, rig.Shell.SelectedPanelNav?.Page);
    }

    [Fact]
    public void The_overview_greets_by_the_time_of_day_and_other_pages_say_what_they_hold()
    {
        var rig = new Rig(); // 15:00 local

        Assert.Equal("Boa tarde. Tudo o que importa hoje, num lugar só.", rig.Shell.PageSubtitle);

        rig.Shell.SelectedNav = rig.Shell.NavItems.Single(n => n.Page == AppPage.Health);
        Assert.Equal("Sono, atividade e treinos, do Google e do Strava.", rig.Shell.PageSubtitle);
        Assert.All(rig.Shell.NavItems, n => Assert.False(string.IsNullOrEmpty(n.Subtitle)));
    }

    [Theory]
    [InlineData(5, "Bom dia.")]
    [InlineData(11, "Bom dia.")]
    [InlineData(12, "Boa tarde.")]
    [InlineData(17, "Boa tarde.")]
    [InlineData(18, "Boa noite.")]
    [InlineData(0, "Boa noite.")]
    [InlineData(4, "Boa noite.")]
    public void The_greeting_follows_the_hour(int hour, string greeting) => Assert.Equal(greeting, ShellViewModel.Greeting(hour));

    [Fact]
    public void Copy_puts_the_compose_command_on_the_clipboard()
    {
        var rig = new Rig();
        rig.Shell.CopyComposeCommandCommand.Execute(null);
        Assert.Equal("docker compose up -d --wait", rig.Clipboard.Text);
    }
}

public class SettingsViewModelTests
{
    private static SettingsViewModel Create(Harness h, FakeStartup? startup = null, FakeHealthAccount? health = null, FakeStravaAccount? strava = null, FakeSalesKeyCheck? stripe = null, FakePaymentKeyCheck? asaas = null) =>
        new(h.Settings, h.Secrets, startup ?? new FakeStartup(), h.Display, health ?? new FakeHealthAccount(), strava ?? new FakeStravaAccount(), h.Control, h.RemoteSignOut, new SiteKeyStore(h.Vault), stripe ?? new FakeSalesKeyCheck(), new PaymentKeyStore(h.Vault), asaas ?? new FakePaymentKeyCheck());

    [Fact]
    public async Task Signing_in_with_strava_updates_the_state_and_refreshes_only_strava()
    {
        var h = new Harness();
        var account = new FakeStravaAccount();
        SettingsViewModel vm = Create(h, strava: account);
        Assert.False(vm.StravaSignedIn);

        await vm.SignInStravaCommand.ExecuteAsync(null);

        Assert.Equal(1, account.SignIns);
        Assert.Equal(WorkMark.Done, vm.StravaMark);
        Assert.True(vm.StravaSignedIn);
        Assert.False(vm.StravaMessageIsError);
        Assert.Equal([SourceIds.Strava], h.Control.Refreshed);
        Assert.False(vm.SignInStravaCommand.CanExecute(null));
        Assert.True(vm.SignOutStravaCommand.CanExecute(null));
        Assert.False(vm.HealthSignedIn); // the Google login is a separate thing
    }

    [Fact]
    public async Task A_failed_strava_login_shows_the_safe_message_and_refreshes_nothing()
    {
        var h = new Harness();
        var account = new FakeStravaAccount { Result = new(false, "Faltou a permissão de ler as atividades.") };
        SettingsViewModel vm = Create(h, strava: account);

        await vm.SignInStravaCommand.ExecuteAsync(null);

        Assert.False(vm.StravaSignedIn);
        Assert.True(vm.StravaMessageIsError);
        Assert.Equal("Faltou a permissão de ler as atividades.", vm.StravaMessage);
        Assert.Equal(WorkMark.None, vm.StravaMark);
        Assert.Empty(h.Control.Refreshed);
    }

    [Fact]
    public async Task Signing_out_of_strava_forgets_the_login()
    {
        var h = new Harness();
        var account = new FakeStravaAccount { IsSignedIn = true };
        SettingsViewModel vm = Create(h, strava: account);
        Assert.True(vm.StravaSignedIn);

        await vm.SignOutStravaCommand.ExecuteAsync(null);

        Assert.Equal(1, account.SignOuts);
        Assert.False(vm.StravaSignedIn);
        Assert.Equal([SourceIds.Strava], h.Control.Refreshed);
    }

    [Fact]
    public async Task Signing_in_with_google_updates_the_state_and_refreshes_only_health()
    {
        var h = new Harness();
        var account = new FakeHealthAccount();
        SettingsViewModel vm = Create(h, health: account);
        Assert.False(vm.HealthSignedIn);
        var marks = new List<WorkMark>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.HealthMark))
            {
                marks.Add(vm.HealthMark);
            }
        };

        await vm.SignInGoogleCommand.ExecuteAsync(null);

        Assert.Equal([WorkMark.Working, WorkMark.Done], marks);
        Assert.True(vm.HealthSignedIn);
        Assert.False(vm.HealthMessageIsError);
        Assert.Equal([SourceIds.Health], h.Control.Refreshed);
        Assert.False(vm.SignInGoogleCommand.CanExecute(null));
        Assert.True(vm.SignOutGoogleCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_failed_google_login_shows_the_safe_message_and_refreshes_nothing()
    {
        var h = new Harness();
        var account = new FakeHealthAccount { Result = new(false, "O login com o Google foi cancelado.") };
        SettingsViewModel vm = Create(h, health: account);

        await vm.SignInGoogleCommand.ExecuteAsync(null);

        Assert.False(vm.HealthSignedIn);
        Assert.True(vm.HealthMessageIsError);
        Assert.Equal("O login com o Google foi cancelado.", vm.HealthMessage);
        Assert.Equal(WorkMark.None, vm.HealthMark);
        Assert.Empty(h.Control.Refreshed);
        Assert.True(vm.SignInGoogleCommand.CanExecute(null));
    }

    [Fact]
    public async Task Signing_out_of_google_forgets_the_login_and_wakes_the_health_source()
    {
        var h = new Harness();
        var account = new FakeHealthAccount { IsSignedIn = true };
        SettingsViewModel vm = Create(h, health: account);
        Assert.True(vm.HealthSignedIn);

        await vm.SignOutGoogleCommand.ExecuteAsync(null);

        Assert.Equal(1, account.SignOuts);
        Assert.False(vm.HealthSignedIn);
        Assert.Equal([SourceIds.Health], h.Control.Refreshed);
        Assert.Empty(h.SignOutRequests.Requested); // local collection: the server is not asked
        Assert.False(vm.HealthMessageIsError);
        Assert.Contains("o acesso foi revogado", vm.HealthMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_local_sign_out_the_provider_did_not_confirm_says_where_to_remove_the_access()
    {
        var h = new Harness();
        var account = new FakeHealthAccount { IsSignedIn = true, Revokes = false };
        SettingsViewModel vm = Create(h, health: account);

        await vm.SignOutGoogleCommand.ExecuteAsync(null);

        Assert.False(vm.HealthSignedIn);
        Assert.True(vm.HealthMessageIsError);
        Assert.Contains("não confirmou a revogação", vm.HealthMessage, StringComparison.Ordinal);
        Assert.Contains("myaccount.google.com/connections", vm.HealthMessage, StringComparison.Ordinal);
    }

    private static Harness RemoteHarness() =>
        new(new MystatsSettings { Collection = new CollectionSettings { Mode = CollectionMode.Remote } });

    [Fact]
    public async Task In_remote_mode_the_server_signs_out_of_google_first_and_the_message_waits_for_its_answer()
    {
        Harness h = RemoteHarness();
        var account = new FakeHealthAccount { IsSignedIn = true, Revokes = false }; // the PC's copy was already dead
        SettingsViewModel vm = Create(h, health: account);

        await vm.SignOutGoogleCommand.ExecuteAsync(null);

        Assert.Equal([SourceIds.Health], h.SignOutRequests.Requested);
        Assert.Equal(1, account.SignOuts);
        Assert.False(vm.HealthSignedIn);
        Assert.False(vm.HealthMessageIsError);
        Assert.Contains("no servidor e neste PC", vm.HealthMessage, StringComparison.Ordinal);
        Assert.Equal(WorkMark.None, vm.HealthMark);
    }

    [Fact]
    public async Task In_remote_mode_a_server_that_could_not_delete_the_strava_login_is_an_error_with_the_way_out()
    {
        Harness h = RemoteHarness();
        h.SignOutRequests.Answer = SignOutOutcome.Failed;
        var account = new FakeStravaAccount { IsSignedIn = true, Revokes = false };
        SettingsViewModel vm = Create(h, strava: account);

        await vm.SignOutStravaCommand.ExecuteAsync(null);

        Assert.Equal([SourceIds.Strava], h.SignOutRequests.Requested);
        Assert.True(vm.StravaMessageIsError);
        Assert.Contains("não conseguiu apagar", vm.StravaMessage, StringComparison.Ordinal);
        Assert.Contains("strava.com/settings/apps", vm.StravaMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_remote_mode_a_server_that_never_answers_ends_the_wait_and_still_forgets_the_pc_copy()
    {
        Harness h = RemoteHarness();
        h.SignOutRequests.Answer = null;
        var account = new FakeHealthAccount { IsSignedIn = true, Revokes = false };
        SettingsViewModel vm = Create(h, health: account);

        Task signingOut = vm.SignOutGoogleCommand.ExecuteAsync(null);
        Assert.False(signingOut.IsCompleted);
        Assert.Equal(WorkMark.Working, vm.HealthMark);
        h.Time.Advance(RemoteSignOut.Timeout + RemoteSignOut.PollInterval);
        await signingOut;

        Assert.Equal(1, account.SignOuts);
        Assert.True(vm.HealthMessageIsError);
        Assert.Contains("não respondeu a tempo", vm.HealthMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task In_remote_mode_an_unreachable_server_database_is_reported_and_the_pc_copy_is_forgotten()
    {
        Harness h = RemoteHarness();
        h.SignOutRequests.Failure = new TimeoutException();
        var account = new FakeHealthAccount { IsSignedIn = true };
        SettingsViewModel vm = Create(h, health: account);

        await vm.SignOutGoogleCommand.ExecuteAsync(null);

        Assert.Equal(1, account.SignOuts);
        Assert.False(vm.HealthMessageIsError); // the PC's revocation was confirmed: the shared grant is gone
        Assert.Contains("Não foi possível falar com o banco do servidor", vm.HealthMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void The_health_loopback_port_must_be_empty_or_a_valid_unprivileged_port()
    {
        SettingsViewModel vm = Create(new Harness());

        vm.HealthLoopbackPort = "80";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.MessageIsError);

        vm.HealthLoopbackPort = "abc";
        vm.SaveCommand.Execute(null);
        Assert.True(vm.MessageIsError);
    }

    [Fact]
    public void Secrets_exclude_the_data_key_and_the_refresh_token()
    {
        SettingsViewModel vm = Create(new Harness());
        Assert.DoesNotContain(vm.Secrets, s => s.Key is SecretKey.DataKey or SecretKey.GoogleRefreshToken or SecretKey.StravaRefreshToken);
        Assert.Equal(8, vm.Secrets.Count);
        Assert.Contains(vm.Secrets, s => s.Key == SecretKey.StravaClientSecret);
    }

    [Fact]
    public void A_secret_shows_where_it_comes_from_and_never_its_value()
    {
        var h = new Harness();
        h.Environment.Set("PLUGGY_CLIENT_ID", "env-secret-value");
        h.Secrets.Set(SecretKey.CloudflareApiToken, "vault-secret-value");
        SettingsViewModel vm = Create(h);

        SecretFieldViewModel pluggy = vm.Secrets.Single(s => s.Key == SecretKey.PluggyClientId);
        SecretFieldViewModel cloudflare = vm.Secrets.Single(s => s.Key == SecretKey.CloudflareApiToken);
        SecretFieldViewModel google = vm.Secrets.Single(s => s.Key == SecretKey.GoogleClientId);

        Assert.Equal("configurado (variável de ambiente)", pluggy.StatusText);
        Assert.Equal("configurado (cofre)", cloudflare.StatusText);
        Assert.Equal("não configurado", google.StatusText);
        Assert.False(pluggy.CanRemove);
        Assert.True(cloudflare.CanRemove);
        Assert.Equal(string.Empty, cloudflare.NewValue);
        Assert.DoesNotContain("secret-value", cloudflare.StatusText + cloudflare.Message);
    }

    [Fact]
    public void Saving_clears_the_typed_value_and_removing_deletes_from_the_vault()
    {
        var h = new Harness();
        SecretFieldViewModel field = Create(h).Secrets.Single(s => s.Key == SecretKey.GoogleClientSecret);

        Assert.False(field.SaveCommand.CanExecute(null));
        field.NewValue = "  typed-value  ";
        Assert.True(field.SaveCommand.CanExecute(null));
        field.SaveCommand.Execute(null);

        Assert.Equal(string.Empty, field.NewValue);
        Assert.Equal("typed-value", h.Secrets.Get(SecretKey.GoogleClientSecret)!.Reveal());
        Assert.Equal("configurado (cofre)", field.StatusText);

        field.RemoveCommand.Execute(null);
        Assert.Null(h.Secrets.Get(SecretKey.GoogleClientSecret));
        Assert.Equal("não configurado", field.StatusText);
    }

    [Fact]
    public async Task Save_writes_sources_item_ids_and_sites()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);

        vm.Sources.Single(s => s.Id == SourceIds.Health).Enabled = false;
        SourceSettingRow ai = vm.Sources.Single(s => s.Id == SourceIds.Ai);
        ai.Interval = ai.Intervals.Single(i => i.Value == TimeSpan.FromMinutes(15));
        vm.PluggyItemIds = "item-1\nitem-2, item-1";
        vm.AddSiteCommand.Execute(null);
        vm.Sites[0].Id = "meu-site";
        vm.Sites[0].Url = "https://meu-site.example.com";
        vm.Sites[0].ZoneId = "zone-1";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.MessageIsError);
        MystatsSettings saved = h.Settings.Current;
        Assert.False(saved.GetSource(SourceIds.Health).Enabled);
        Assert.Equal(TimeSpan.FromMinutes(15), saved.GetSource(SourceIds.Ai).Interval);
        Assert.Equal(["item-1", "item-2"], saved.Finance.PluggyItemIds);
        SiteSettings site = Assert.Single(saved.Sites);
        Assert.Equal("meu-site", site.Name);
        Assert.Equal("zone-1", site.CloudflareZoneId);
        Assert.Null(site.WebAnalyticsSiteTag);
    }

    [Theory]
    [InlineData("Id Inválido", "https://x.example.com")]
    [InlineData("ok", "ftp://x.example.com")]
    [InlineData("ok", "sem-esquema")]
    public async Task Invalid_sites_are_refused(string id, string url)
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);
        vm.AddSiteCommand.Execute(null);
        vm.Sites[0].Id = id;
        vm.Sites[0].Url = url;

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(vm.MessageIsError);
        Assert.Empty(h.Settings.Current.Sites);
    }

    [Fact]
    public async Task A_source_applies_at_once_and_offers_its_default_the_usual_intervals_and_the_one_in_use()
    {
        var h = new Harness(new MystatsSettings().WithSource(SourceIds.Finance, new SourceSettings { Interval = TimeSpan.FromMinutes(90) }));
        SettingsViewModel vm = Create(h);

        Assert.Equal("6 horas (padrão)", vm.FinanceSource.Intervals[0].Text);
        Assert.Equal("1 h 30 min", vm.FinanceSource.Interval!.Text);
        Assert.DoesNotContain(vm.FinanceSource.Intervals, i => i.Value < TimeSpan.FromMinutes(15));
        Assert.Contains(vm.UptimeSource.Intervals, i => i.Value == TimeSpan.FromMinutes(1));

        vm.FinanceSource.Interval = vm.FinanceSource.Intervals[0];
        vm.StravaSource.Enabled = false;
        await Task.Delay(30, TestContext.Current.CancellationToken);

        Assert.Null(h.Settings.Current.GetSource(SourceIds.Finance).Interval);
        Assert.False(h.Settings.Current.GetSource(SourceIds.Strava).Enabled);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public async Task Typing_shows_the_save_bar_until_it_is_saved_discarded_or_undone()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);
        Assert.False(vm.ShowsSaveBar);

        vm.PluggyItemIds = "item-1";
        Assert.True(vm.HasChanges);
        vm.PluggyItemIds = string.Empty;
        Assert.False(vm.HasChanges);

        vm.PluggyItemIds = "item-1";
        vm.DiscardCommand.Execute(null);
        Assert.Equal(string.Empty, vm.PluggyItemIds);
        Assert.False(vm.ShowsSaveBar);

        vm.PluggyItemIds = "item-1";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.False(vm.HasChanges);
        Assert.True(vm.ShowsSaveBar);
        Assert.Equal("Alterações salvas.", vm.Message);

        vm.Show(SettingsArea.Ai);
        Assert.False(vm.ShowsSaveBar);
    }

    [Fact]
    public async Task A_new_site_gets_its_id_from_the_name_and_https_in_front_of_the_address()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);

        foreach (string url in new[] { "loja.example.com", "https://outra.example.com/" })
        {
            vm.AddSiteCommand.Execute(null);
            Assert.False(vm.HasChanges && vm.Sites.Count == 1);
            vm.Sites[0].Name = "Loja São João";
            vm.Sites[0].Url = url;
        }

        vm.AddSiteCommand.Execute(null); // left blank
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.MessageIsError, vm.Message);
        Assert.Equal(["loja-sao-joao", "loja-sao-joao-2"], h.Settings.Current.Sites.Select(s => s.Id).Order());
        Assert.Contains(h.Settings.Current.Sites, s => s.Url == "https://loja.example.com");
        Assert.Equal(2, vm.Sites.Count);
        Assert.All(vm.Sites, s => Assert.False(s.IsNew || s.IsEditing));
    }

    [Fact]
    public async Task Saving_keeps_the_cloudflare_account_of_the_sites()
    {
        var site = new SiteSettings { Id = "blog", Name = "Blog", Url = "https://blog.example.com", WebAnalyticsSiteTag = "tag", CloudflareAccountId = "account" };
        var h = new Harness(new MystatsSettings { Sites = [site] });
        SettingsViewModel vm = Create(h);
        Assert.Equal("conta visitas", vm.Sites[0].VisitsText);

        vm.AddSiteCommand.Execute(null);
        Assert.Equal("account", vm.Sites[0].AccountId);
        vm.Sites[0].Url = "novo.example.com";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Contains(site, h.Settings.Current.Sites);
        SiteSettings added = h.Settings.Current.Sites.Single(s => s.Id != "blog");
        Assert.Equal(("novo-example-com", "novo.example.com"), (added.Id, added.Name));
        Assert.Null(added.CloudflareAccountId);

        vm.Sites.Single(s => s.Id == "blog").AccountId = string.Empty;
        Assert.Equal("falta o ID da conta", vm.Sites.Single(s => s.Id == "blog").VisitsText);
    }

    private static MystatsSettings TwoSites() => new()
    {
        Sites = [new SiteSettings { Id = "loja", Name = "Loja", Url = "https://loja.example.com" }, new SiteSettings { Id = "blog", Name = "Blog", Url = "https://blog.example.com" }],
    };

    [Fact]
    public async Task The_stripe_key_of_a_site_goes_straight_to_the_vault_and_starts_a_read()
    {
        var h = new Harness(TwoSites());
        SettingsViewModel vm = Create(h);
        Assert.False(vm.SellsSomething); // nothing about sales until a site has a key
        SecretFieldViewModel key = vm.Sites[0].StripeKey!;

        key.NewValue = " rk_live_fake_1 ";
        await key.SaveCommand.ExecuteAsync(null);

        Assert.Equal("rk_live_fake_1", h.Vault.Read("StripeKey:loja"));
        Assert.Null(h.Vault.Read("StripeKey:blog"));
        Assert.Equal((true, "configurado (cofre)", string.Empty, string.Empty), (key.IsConfigured, key.StatusText, key.NewValue, key.Progress));
        Assert.True(vm.SellsSomething);
        Assert.False(vm.HasChanges);
        Assert.Equal([SourceIds.SitesSales], h.Control.Refreshed);
        Assert.DoesNotContain("rk_live", System.Text.Json.JsonSerializer.Serialize(h.Settings.Current, JsonSettingsStore.JsonOptions), StringComparison.Ordinal);

        SettingsViewModel again = Create(h);
        again.EditSiteCommand.Execute(again.Sites[0]);
        Assert.True(again.Sites[0].ShowsSales);
        again.EditSiteCommand.Execute(again.Sites[1]);
        Assert.False(again.Sites[1].ShowsSales);
    }

    [Fact]
    public async Task The_asaas_key_is_checked_and_stays_in_the_vault_of_this_pc()
    {
        var h = new Harness();
        var asaas = new FakePaymentKeyCheck { Problem = "O Asaas recusou a chave." };
        SettingsViewModel vm = Create(h, asaas: asaas);
        SecretFieldViewModel key = Assert.Single(vm.PaymentSecrets);
        Assert.False(vm.PaymentsReady);

        key.NewValue = "$aact_hmlg_exemplo";
        await key.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("O Asaas recusou a chave.", false), (key.Message, vm.PaymentsReady));
        Assert.Null(h.Vault.Read(PaymentKeyStore.VaultName));

        asaas.Problem = null;
        await key.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("$aact_hmlg_exemplo", true, string.Empty), (h.Vault.Read(PaymentKeyStore.VaultName), vm.PaymentsReady, key.NewValue));

        // Not one of the fixed secrets: those can come from the environment and are copied to the server's vault.
        Assert.DoesNotContain(vm.Secrets, s => s.Label == key.Label);
        Assert.DoesNotContain(SecretCatalog.All, k => k.ToString() == PaymentKeyStore.VaultName);
        Assert.DoesNotContain("aact", System.Text.Json.JsonSerializer.Serialize(h.Settings.Current, JsonSettingsStore.JsonOptions), StringComparison.Ordinal);

        key.AskRemovalCommand.Execute(null);
        key.RemoveCommand.Execute(null);
        Assert.False(vm.PaymentsReady);
    }

    [Fact]
    public async Task A_stripe_key_with_a_problem_is_not_stored_and_stays_typed()
    {
        var h = new Harness(TwoSites());
        var stripe = new FakeSalesKeyCheck { Problem = "Esta chave é do modo de teste." };
        SecretFieldViewModel key = Create(h, stripe: stripe).Sites[0].StripeKey!;

        key.NewValue = "rk_test_fake_1";
        await key.SaveCommand.ExecuteAsync(null);

        Assert.Equal(("Esta chave é do modo de teste.", "rk_test_fake_1", false), (key.Message, key.NewValue, key.IsConfigured));
        Assert.Null(h.Vault.Read("StripeKey:loja"));

        stripe.Problem = null;
        await key.SaveCommand.ExecuteAsync(null);
        Assert.Equal((string.Empty, true), (key.Message, key.IsConfigured));
    }

    [Fact]
    public async Task A_removed_site_takes_its_stripe_key_with_it_once_saved()
    {
        var h = new Harness(TwoSites());
        h.Vault.Write("StripeKey:loja", "rk_live_fake_1");
        h.Vault.Write("StripeKey:blog", "rk_live_fake_2");
        SettingsViewModel vm = Create(h);

        vm.RemoveSiteCommand.Execute(vm.Sites[0]);
        Assert.NotNull(h.Vault.Read("StripeKey:loja"));
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Null(h.Vault.Read("StripeKey:loja"));
        Assert.NotNull(h.Vault.Read("StripeKey:blog"));
        Assert.Equal("Alterações salvas.", vm.Message);

        vm.AddSiteCommand.Execute(null);
        Assert.Null(vm.Sites[0].StripeKey); // a new site is saved first
    }

    [Fact]
    public async Task A_problem_opens_the_section_and_the_site_it_is_in()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);
        vm.AddSiteCommand.Execute(null);
        SiteRow site = vm.Sites[0];
        site.Name = "Loja";
        site.Url = "sem endereço";
        vm.EditSiteCommand.Execute(site);
        Assert.False(site.IsEditing);
        vm.Show(SettingsArea.General);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal(SettingsArea.Sites, vm.SelectedSection.Area);
        Assert.True(site.IsEditing);
        Assert.NotEqual(string.Empty, site.Error);
        Assert.Contains("Loja", vm.Message);

        site.Url = "loja.example.com";
        Assert.Equal(string.Empty, site.Error);
        Assert.False(vm.MessageIsError);
        vm.RemoveSiteCommand.Execute(site);
        Assert.False(vm.HasChanges);
    }

    [Fact]
    public void The_list_of_sites_is_searched_by_name_and_address_when_it_is_long()
    {
        SiteSettings[] sites = [.. Enumerable.Range(1, 9).Select(i => new SiteSettings { Id = $"s{i}", Name = i == 4 ? "Portfólio" : $"Site {i}", Url = $"https://n{i}.example.com" })];
        SettingsViewModel vm = Create(new Harness(new MystatsSettings { Sites = sites }));
        Assert.True(vm.ShowsSiteSearch);
        Assert.False(Create(new Harness(new MystatsSettings { Sites = sites[..8] })).ShowsSiteSearch);

        vm.SiteSearch = "portfolio";
        Assert.Equal(["s4"], vm.Sites.Where(s => s.IsShown).Select(s => s.Id));
        vm.SiteSearch = "n7.";
        Assert.Equal(["s7"], vm.Sites.Where(s => s.IsShown).Select(s => s.Id));
        vm.SiteSearch = string.Empty;
        Assert.All(vm.Sites, s => Assert.True(s.IsShown));
    }

    [Fact]
    public async Task The_menu_says_what_each_section_still_needs()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);
        string State(SettingsArea area) => vm.Sections.Single(s => s.Area == area).State;

        Assert.Equal("falta a credencial", State(SettingsArea.Finance));
        foreach (SecretFieldViewModel secret in vm.PluggySecrets.Concat(vm.GoogleSecrets))
        {
            secret.NewValue = "value";
            secret.SaveCommand.Execute(null);
        }

        Assert.Equal("falta a conexão", State(SettingsArea.Finance));
        Assert.Equal("falta entrar", State(SettingsArea.Health));
        vm.PluggyItemIds = "item-1";
        await vm.SaveCommand.ExecuteAsync(null);
        await vm.SignInGoogleCommand.ExecuteAsync(null);
        Assert.Equal("pronto", State(SettingsArea.Finance));
        Assert.Equal("pronto", State(SettingsArea.Health));

        vm.FinanceSource.Enabled = false;
        Assert.Equal("desligado", State(SettingsArea.Finance));

        vm.RemoteCollection = true;
        Assert.Equal("no servidor", State(SettingsArea.Finance));
        Assert.Equal("pronto", State(SettingsArea.Ai));
        vm.Show(SettingsArea.Finance);
        Assert.NotEqual(string.Empty, vm.Notice);
        vm.Show(SettingsArea.Database);
        Assert.Equal(string.Empty, vm.Notice);
    }

    [Fact]
    public void The_page_always_shows_a_section()
    {
        SettingsViewModel vm = Create(new Harness());
        vm.Show(SettingsArea.Sites);
        vm.SelectedSection = null!;
        Assert.Equal(SettingsArea.Sites, vm.SelectedSection.Area);
    }

    [Fact]
    public void Removing_a_secret_asks_first_and_changing_it_can_be_given_up()
    {
        var h = new Harness();
        h.Secrets.Set(SecretKey.CloudflareApiToken, "vault-secret-value");
        SecretFieldViewModel field = Create(h).CloudflareSecrets.Single();
        Assert.False(field.IsEditing);

        field.EditCommand.Execute(null);
        field.NewValue = "typed";
        field.CancelCommand.Execute(null);
        Assert.False(field.IsEditing);
        Assert.Equal(string.Empty, field.NewValue);

        field.AskRemovalCommand.Execute(null);
        Assert.True(field.IsConfirmingRemoval);
        field.CancelCommand.Execute(null);
        Assert.Equal("vault-secret-value", h.Secrets.Get(SecretKey.CloudflareApiToken)!.Reveal());

        field.AskRemovalCommand.Execute(null);
        field.RemoveCommand.Execute(null);
        Assert.False(field.IsConfirmingRemoval);
        Assert.True(field.IsEditing);
    }

    [Fact]
    public async Task The_sleep_goal_and_demonstration_mode_apply_at_once()
    {
        var h = new Harness(new MystatsSettings { Health = new HealthSettings { SleepGoalMinutes = 440 } });
        SettingsViewModel vm = Create(h);
        Assert.Equal("7 h 20 min", vm.SleepGoal!.Text);

        vm.SleepGoal = vm.SleepGoals.Single(g => g.Minutes == 450);
        vm.DemoMode = true;
        await Task.Delay(30, TestContext.Current.CancellationToken);

        Assert.Equal(450, h.Settings.Current.Health.SleepGoalMinutes);
        Assert.True(h.Settings.Current.DemoMode);
    }

    [Fact]
    public async Task A_switch_that_cannot_be_saved_goes_back()
    {
        var h = new Harness();
        SettingsViewModel vm = Create(h);
        h.Settings.Failure = new IOException("disk");

        vm.CloseToTray = false;
        await Task.Delay(30, TestContext.Current.CancellationToken);

        Assert.True(vm.CloseToTray);
        Assert.True(vm.MessageIsError);
        Assert.True(vm.ShowsSaveBar);
    }

    [Fact]
    public async Task Toggles_apply_at_once()
    {
        var h = new Harness();
        var startup = new FakeStartup();
        SettingsViewModel vm = Create(h, startup);

        vm.StartWithWindows = true;
        vm.CloseToTray = false;
        vm.HideValues = true;
        await Task.Delay(30, TestContext.Current.CancellationToken);

        Assert.True(startup.IsOn);
        Assert.False(h.Settings.Current.CloseToTray);
        Assert.True(h.Settings.Current.HideValues);
        Assert.True(h.Display.HideValues);
    }
}
