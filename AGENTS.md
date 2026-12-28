# AGENTS.md

Instructions for AI agents and contributors working in this repository. The plan is in `Docs/Plano de implementação.md`.

## What this is

Mystats is an open source Windows dashboard (.NET 10 + WPF) that gathers finance (Pluggy), AI usage (MiniInfos code), site analytics (Cloudflare) and health (Google Health API). Data is stored in a local MongoDB. **The repository is public and the owner runs the app with real data**, so rule number one is: no secret and no personal data ever enters the repository.

## Privacy and secrets (non-negotiable)

- **Public repository.** Nothing personal in commits, PRs, docs, fixtures or screenshots. Use fictitious names (`Ana`), invented values, `example.com` domains and fake IDs.
- **Configuration in one place.** Environment variables and the credential vault are read only in `Mystats.Core/Config`. Everything else receives injected config.
- **Secrets live in the Windows Credential Manager**, with environment variables as an alternative: Pluggy credentials, Cloudflare token, Google client and refresh token, the Stripe key of each site, the Asaas key, MongoDB connection string. Never in a repository file or in `settings.json`.
- **No secret has a default value** in code, tests, fixtures or `compose.yaml`. `.env.example` has names only. `.env*` stays out of git.
- **Never log or display** a secret, token, connection string, transaction description or health value. The Settings screen writes to the vault and only shows "configured".
- **Execution sessions do not read real data**: not the local Mongo, not `%APPDATA%\Mystats`, `%LOCALAPPDATA%\Mystats`, the former `%APPDATA%\Allstats`, `%LOCALAPPDATA%\Allstats`, `%APPDATA%\Cockpit` and `%LOCALAPPDATA%\Cockpit`, `%LOCALAPPDATA%\MiniInfos`, `~/.claude`, nor the `PLUGGY_*`, `CLOUDFLARE_*`, `GOOGLE_*`, `MYSTATS_*`, `ALLSTATS_*`, `COCKPIT_*` or `WALLET_*` variables. Tests use fictitious data and a temp folder.
- **No port open to the outside.** MongoDB publishes only on `127.0.0.1` and requires a user and password. The Google login opens an ephemeral loopback listener only during login.
- **Secret scanning:** gitleaks runs in CI and in the pre-commit hook (`git config core.hooksPath .githooks`). GitHub secret scanning and push protection are on.

## Former names (Allstats, Cockpit)

The app was called **Cockpit** until early December 2026 and **Allstats** until it became Mystats, later in December 2026. The old names stay in exactly one place, `LegacyNames` in `Mystats.Core/Config/LegacyNameMigration.cs` (one `LegacyName` per former name, newest first), and are read only to carry an existing install over:

- `LegacyNameMigration` runs once at app start (before the settings are read; never in an isolated run, i.e. when `MYSTATS_SETTINGS_DIR`, `MYSTATS_DATA_DIR` or `MYSTATS_VAULT_PREFIX` is set). It takes the **newest** former name with a settings folder, a data folder or a data key in the vault (Allstats, else Cockpit) and **copies** its `%APPDATA%` and `%LOCALAPPDATA%` folders and its vault entries (`Allstats:*` or `Cockpit:*`) to the new names, never overwriting what exists, never deleting the originals and never reading an older name (a token signed out under Allstats must not come back from Cockpit). It writes that name's database (`allstats` or `cockpit`) into `settings.json` when the file names none, so the data stays where it is (an Allstats install that came from Cockpit already names `cockpit`; new installs use `mystats`), skips the earlier marker `migrated-from-cockpit.done` and leaves `migrated-from-former-name.done` in the data folder so it never runs again. If it fails the app stops with a message and retries on the next start.
- `ProcessEnvironmentVariables` falls back from an unset `MYSTATS_X` to `ALLSTATS_X`, then `COCKPIT_X`. The compose files read only `MYSTATS_*`: a required variable nested in another one's default (`${A:-${B:?}}`) stops the Compose of Ubuntu 24.04 (2.40, the EC2 instance's) whenever `B` is unset, even with `A` set, and `deploy/aws/check-compose.py` refuses it. The local Mongo volume is `mystats-mongo`; a database from before the rename lives in `cockpit_cockpit-mongo`, which `MYSTATS_MONGO_VOLUME` selects.
- `MYSTATS_DATABASE` (read by `JsonSettingsStore`) names the database for servers without a settings file, such as the MCP image reading an `allstats` or `cockpit` database.
- The installer keeps the Cockpit `AppId`, so it upgrades an Allstats or Cockpit install in place, moves it to `Programs\Mystats`, replaces the Start menu and startup shortcuts and removes `Programs\Allstats` and `Programs\Cockpit`. The app also replaces `Startup\Allstats.lnk` and `Startup\Cockpit.lnk` on its first start.
- The demo generator's seed keeps its old text on purpose: changing it would change all demo data.
- On screen the window shows neither the name nor a logo (a personal panel). Only the taskbar, Alt+Tab, the tray and notifications say "Mystats"; the title bar draws no caption or icon (`SetWindowThemeAttribute`) and the icon has no letter.

## App icon

- The icon is a black rounded square with an isometric mesh of grey wave lines (the middle one white) shedding grains of sand onto a dotted floor: black, white and grey only, plus a red dot in the tray when there are alerts. Sizes under 32 px keep only three thicker lines.
- It exists only as code, `Mystats.App/Infrastructure/AppIconPainter.cs` (a small distance-based rasterizer and an .ico writer): the repository holds no image. The app paints it at run time for the taskbar, Alt+Tab and the tray (`AppIcon`).
- The build compiles the same file as the `WriteAppIcon` task (`RoslynCodeTaskFactory` in `Mystats.App.csproj`), which writes `obj\mystats.ico`; `ApplicationIcon` embeds it in the .exe for Explorer, the Start menu, the shortcuts and Installed apps. The app compiles the file with `MYSTATS_APP` defined, which keeps the task class out. Because the task compiles it against netstandard 2.0 with no implicit usings, the file keeps a block namespace, explicit usings and no API newer than netstandard 2.0 (no `System.Drawing`).

## Layout

```
src/Mystats.App/      WPF: windows, cards, tray, Settings
src/Mystats.Core/     UI-free domain: config, scheduler, collectors, rules
src/Mystats.Data/     MongoDB: repositories, indexes, field encryption
src/Mystats.Sources.Ai/    AI usage collector over the MiniInfos code (linked sources, no UI)
src/Mystats.Sources.Sites/ Site collectors: uptime probe, Cloudflare analytics (GraphQL) and Stripe sales
src/Mystats.Sources.Health/ Health collectors: Google Health API and Strava, with their logins (OAuth 2.0, loopback redirect)
src/Mystats.Mcp/      read-only remote MCP server over the same MongoDB (ASP.NET Core, Dockerfile)
src/Mystats.Worker/   server worker: finance, health, Strava and sites collectors in a Linux container; `seed-secrets` command
src/Mystats.Vault.Aws/ ISecretVault over AWS Secrets Manager (server vault)
tests/Mystats.Tests/       xUnit v3, unit tests (Windows, no Docker)
tests/Mystats.Sources.Ai.Tests/  xUnit v3, AI collector tests (fake providers, temp folders, no Docker)
tests/Mystats.Sources.Sites.Tests/  xUnit v3, sites collector tests (fake HTTP handler and probe, loopback server, no Docker)
tests/Mystats.Sources.Health.Tests/  xUnit v3, health collector and login tests (fake HTTP handler, fake browser, loopback on an ephemeral port, fake clock, no Docker)
tests/Mystats.Data.Tests/  xUnit v3, tests against a real MongoDB via Testcontainers (needs Docker)
tests/Mystats.Mcp.Tests/   xUnit v3, MCP server tests: in-process host over a Testcontainers MongoDB (needs Docker)
tests/Mystats.Worker.Tests/  xUnit v3, worker tests: AWS vault over a fake client, seeding, the host over a Testcontainers MongoDB (needs Docker)
external/MiniInfos/   git submodule, read-only, pinned to a commit
installer/            Inno Setup script (`Mystats.iss`) and `build.ps1`
compose.yaml          local MongoDB, 127.0.0.1 only
compose.mcp.yaml      optional MCP server on top of compose.yaml, 127.0.0.1 only
compose.worker.yaml   optional collection worker on top of compose.yaml, no port
compose.cloud.yaml    EC2 overrides: Caddy (HTTPS), worker on the host network, MCP behind the proxy, a MongoDB user per service
deploy/aws/           CloudFormation, instance bootstrap and the `mystats` command (Docs/AWS.md)
Docs/                 plan and documentation
```

Project dependencies: `App` → `Core`, `Data`, `Sources.*`; `Sources.*` → `Core`, `Data`; `Mcp` → `Core`, `Data`; `Worker` → `Core`, `Data`, `Sources.Finance|Health|Sites`, `Vault.Aws`; `Vault.Aws` → `Core`; `Data` → `Core`; `Core` references nothing. Screens read only from MongoDB, never directly from a source; collectors write to MongoDB.

## Conventions

- Code, identifiers, commit messages and PRs in **English**; on-screen text in **Portuguese**.
- Zoom: Ctrl + mouse wheel (and Ctrl + "+" / "-" / "0") scales the whole window between 50% and 200% (`ZoomSteps`, Core) with a `LayoutTransform`, so the layout reflows and the font icons scale; the level is kept in `settings.zoom`, and a change of the zoom alone does not re-read the pages.
- Look ("Horizonte"): a near-black ground and, behind every page, one light in the colour of the open area with a curved horizon under it (`Controls/HorizonSky`, painted in code). `AreaLight.Brush` is that colour and the `AccentBrush` of the theme, so buttons, switches and marks follow it. A page marks what rests on the line with `Horizon.IsLine` and its big number with `Horizon.NumberCaption`; the header repeats the number once it scrolls away. `PageHero` is that opening for most pages. Blocks have no box, only a hairline over them (`Card`); boxes (`Inset`) are for small tiles. Buttons and fields are pills. The font is Hanken Grotesk, inside the .exe (`Mystats.App/Fonts`, weights 400 to 700, version 3.014, SIL OFL 1.1: `OFL.txt` stays beside the files and in the app); `DisplayFont` and `TextFont` name it first, and Segoe draws only the characters it lacks.
- The overview opens with a deck of cards (`CardDeck`, `CardShadow`): Sono, Finanças, IA, Sites and Saúde. The one in the middle (`OverviewViewModel.Picked`, Finanças at first) gives the page its number and its light; a click on another brings it to the middle, and a click on the middle one opens its page.
- The side menu has the pages, the state of each source ("Fontes de dados") and the fullest AI limit at the bottom; the bell shows only the alerts. **Sites is a space of its own**, a second page of the app beside the panel (`ShellViewModel.SitesNav`, not in `NavItems`): the "Painel / Sites" switch at the top of the side menu opens it, and there the menu gives way to the search, the filters and the list of sites. `SitesView` is made for many sites: all of them together (figures, visits, ranking, table) or, once one is picked, that site, which stays picked by id across reads. The overview card names at most `SitesViewModel.CardSites` sites. Each area has its colours (light, sky, card and chart, `AreaLook.ColorsOf`) and an icon drawn as lines (`AreaIcon`, `AreaLook.IconOf`): a brain for AI (the owner's drawing), a gear for Settings. A state is a shape as well as a colour (`StateMark`: circle, diamond, square).
- **The side menu narrows to its icons** (its button, or Ctrl + B; `ShellViewModel.IsMenuNarrow`, kept in `settings.narrowMenu`; like the zoom, it re-reads nothing) and the page takes the room. What the wide menu says stays in reach: names go to tooltips, a source in trouble marks the corner of its icon (`StateMark.OnlyTrouble`), the AI limit is its percentage and a site is its initials with its mark. In XAML the styles `WideMenu` and `NarrowMenu` pick what shows in each; whatever joins the menu needs both.
- Charts are drawn by the app (`ChartView`, `ChartScale`, `MiniBars`, `Sparkline`), with no chart package. Counts use bars from zero; only a level such as net worth uses an axis that does not start at zero. Charts use the area's chart colour, never its light; each AI has a colour of its own (`Palette.Of`).
- The Sites page has a globe (`Controls/GlobeView`) with a point per country that has traffic, beside the "Países" list; both appear only when there is a country to show. It turns by itself, stops under the mouse, can be dragged and goes to the country clicked in the list. The repository holds no picture of it: the land is a bit mask (`GlobeLand`) and the countries a table (`Formatting/Countries`), both made from Natural Earth (public domain), with the names of Unicode CLDR. It works only while on screen and stands still when Windows shows no animations.
- **Visits leave the robots out** (`BrowserVisits`, `Mystats.Sources.Sites`): for a site with a zone they come from the zone, counting only the user agents that also fetched styles, scripts, fonts or images that day, because Web Analytics samples and showed zeros. A day whose sample is too small is `null`, never a guess. The user agent is compared and not stored. The page of one site has "Páginas mais vistas" and "De onde vêm as visitas" (origins come only from Web Analytics); each card shows only when it has something to say, and the page of all sites has neither. Details: `Docs/Sites - coletores.md`.
- **Sales (Stripe) appear only for a site that sold something in the last 365 days** (`SiteMoney.HasSales`): the chart and account cards, the "Líquido" column of the table and the line of the overview card. Without a sale, or without a key, no page says anything about sales, and the "Buscar vendas" switch of Settings shows only once a site has a key.
- Settings has one section per service (`SettingsSection`), and its menu says what each one still needs. **Switches and choices apply at once**; only what is typed (Item IDs, sites, the fixed login port) waits for the save bar, which appears when there is something to save. A problem opens the section and the site it is in. `SiteRow` must carry every field of `SiteSettings`: a field it leaves out is lost on save.
- Small commits in conventional style (`feat:`, `fix:`, `chore:`, `ci:`, `docs:`, `test:`, `refactor:`).
- Branches: commit directly on `dev` (no feature branches or worktrees unless the owner asks for one). Pull requests go only from `dev` to `main`, and `main` receives only those merges.
- `Nullable` and `ImplicitUsings` are on, and `TreatWarningsAsErrors` is on: the build must have zero warnings.
- Package versions live only in `Directory.Packages.props` (central package management). New dependencies need approval.
- The submodule `external/MiniInfos` is never edited here; updating it means moving the pointer.
- Third-party GitHub Actions are pinned by commit SHA with the version in a comment. CI permissions stay at `contents: read`.

## Build and test

```powershell
dotnet build -c Release
dotnet test -c Release
```

`dotnet test` uses the Microsoft Testing Platform runner (set in `global.json`), as required by xUnit v3 on the .NET 10 SDK.

`Mystats.Data.Tests` needs Docker running (Testcontainers starts a throwaway `mongo:8` with disposable credentials). In CI it runs in its own `data-tests` job on `ubuntu-latest`; the Windows job runs only `Mystats.Tests`, because the Windows runner cannot run Linux containers. Tests never touch the owner's real vault entries (`Mystats:*`): the Credential Manager test uses a random `Mystats-Test-<guid>:` prefix and removes what it creates.

## Core contracts (T02)

- Config, vault and environment: only in `Mystats.Core/Config` (`ISettingsStore`, `ISecretStore`, `SecretKey`). Everything else gets them injected.
- Time: always `TimeProvider`. Instants are UTC; the *day* is the local date as `yyyy-MM-dd` (`DayKey`).
- Money: `decimal`, stored as `Decimal128`. Transactions store a positive amount plus a direction.
- Sensitive text goes through `IFieldProtector` with the context `collection.field`; repositories do it for you.
- A collector implements `ICollector`, throws `CollectorException` with a safe message (no data, no URL) and is run by `CollectorScheduler`. Screens read only the `I*OverviewQuery` interfaces.
- A provider's API client (Pluggy, Google, Strava, Cloudflare, Stripe, Asaas) uses `ApiHttpHandler.Create()` as its primary handler: it never follows a redirect, which would carry a key header, or with a 307/308 a form with a secret, to another host. The uptime probe follows redirects but connects only to public addresses (`PublicAddress`), checked on every connection, and never through a proxy.
- Call `DatabaseInitializer.InitializeAsync` once at startup, and again after the database changes (demonstration mode).

## AI source (T04)

- `Mystats.Sources.Ai` compiles the MiniInfos provider, subscription and storage sources by linked `Compile Include` (as `external/MiniInfos/desktop/MiniInfos.Desktop.csproj` does), without any UI. Only `MiniInfosUsageSource` touches MiniInfos types; the collector depends on `IAiUsageSource`, so tests use fakes.
- **No test creates the real MiniInfos providers**: they read the owner's chat logs from the user profile, which cannot be redirected. Tests use fake `IUsageProvider`s or fake `IAiUsageSource`s, and temp folders.
- MiniInfos reads `MINIINFOS_DATA_DIR` once into a static. `AddMystatsAiSource()` (and the adapter, before it creates the providers) sets it to `MystatsPaths.AiDataDir` (`%LOCALAPPDATA%\Mystats\ai`), so Mystats keeps its own ledgers and never writes into an installed MiniInfos' folder.
- On the first collection, if `AiDataDir` has no ledger and `MystatsPaths.MiniInfosSourceDirectory` (`%LOCALAPPDATA%\MiniInfos`, `MYSTATS_MINIINFOS_SOURCE_DIR` in tests) exists, `AiDataImporter` **copies** the ledgers and `subscriptions.json` (bytes only, source read-only) and writes `import.done`.
- Register with `services.AddMystatsAiSource()` after `AddMystatsCore()` and `AddMystatsData()`.

## Sales source (Stripe)

- `Mystats.Sources.Sites/Sales` has the `sites.sales` collector (every hour). Only the app registers it, with `services.AddMystatsSalesSource()`; it runs on the PC in remote mode too (`CollectionSettings.RunsInApp`), because its keys exist only in the PC's vault. Details: `Docs/Sites - coletores.md`.
- **One key per site** (`ISiteKeyStore`, vault entry `StripeKey:<site id>`), not a `SecretKey`: no environment variable, never copied by `seed-secrets`. `ISalesKeyCheck` accepts only a restricted live key (`rk_live_`) that Stripe takes; a secret key (`sk_`) or a test one is refused. Removing a site in Settings deletes its key.
- It reads `GET /v1/balance_transactions` only, nothing about customers, and writes one `sites_sales` document per site and local day, empty days too. `SalesBook` says which `reporting_category` is a sale, a refund, a fee or only money changing place. Net = gross - refunds - fees; currencies are never added together.
- **No test calls Stripe**: tests use `FakeStripe` (a fake HTTP handler), a fake clock and an in-memory vault. Never log or show a key or an amount in a message.

## Health source (T10)

- `Mystats.Sources.Health` has the `health` collector (every 2 hours) and the Google login. Details, the confirmed-vs-assumed split of the API and the OAuth client setup are in `Docs/Saúde - coletor.md`.
- Login: OAuth 2.0 + PKCE (`S256`) through the system browser, redirect `http://127.0.0.1:<ephemeral port>/` (`Health.LoopbackPort` in `settings.json` fixes the port for a "Web Server" client). The `TcpListener` exists only while a login runs, takes one return with the expected `state` and closes; a return with another `state` gets a 400 and the login keeps waiting until its timeout. The refresh token goes to the vault (`GoogleRefreshToken`); the access token lives in memory only. Read-only scopes only.
- It reads every type the three scopes allow (`HealthCatalog`; not nutrition, ECG, IRN or the write-only women's-health types): daily roll-ups into `health_rollups_daily`, 5-minute `rollUp` windows of the minute/second streams (heart rate min/avg/max, steps, calories…) into `health_intraday` (one document per type and day), and the raw `reconcile` points into `health_points`, encrypted (`health_points.points`). `health_daily` (the screen) is derived from the same reads. Each read covers whole local days and replaces them; rollups are chunked to the API's 14/90-day range limits.
- Sleep: besides `SleepMinutes`, `health_daily` keeps the main night's window, time in bed, stage minutes (deep, light, REM, awake) and time to fall asleep (`HealthMapper.MainSleep`: `metadata.mainSleep`, else the longest; stages from `stagesSummary`, else summed `stages`). The sleep debt (`SleepRules.Debt`, Core) is the sum of `max(0, goal - slept)` over the last 7 days with a record: a night without a record is unknown, a long night does not pay back a short one. The goal is `settings.health.sleepGoalMinutes` (default 480, 180 to 840).
- An `invalid_grant` answer deletes the refresh token and the source reports `Unauthorized` ("sign in again"); the screens keep showing the stored data.
- **No test calls Google or opens a browser**: tests use a fake HTTP handler, `IBrowserLauncher` fakes, a fake clock (`TimeProvider`, never `Task.Delay`) and a loopback port picked by the OS. Never log or show a code, a token, the client secret, a URL with `code=` or a health value.
- Register with `services.AddMystatsHealthSource()` after `AddMystatsCore()` and `AddMystatsData()`.

## Strava source

- `Mystats.Sources.Health/Strava` has the `health.strava` collector (every hour) and the Strava login. It is a **companion** of the health area: `HealthViewModel` shows its data in the "Treinos · Strava" section and its status there, but it does not drive the Saúde status pill. Details: `Docs/Strava - coletor.md`.
- **Strava wins the workouts.** The section also shows the Google `exercise` sessions (`health_points`, last 371 days, read by `GoogleWorkouts`, Core), but only those no Strava activity covers: `TrainingRules.Merge` drops a Google session whose time overlaps a Strava activity (give or take 2 minutes, whatever sport each side named), so a run or walk recorded by both shows once, with Strava's numbers. The rest of the Saúde page (steps, distance, sleep, heart rate…) stays Google's. A Google session has `Source = Google`, id 0, and "· Google" after its sport on screen.
- Login: OAuth 2.0 through the system browser, redirect `http://127.0.0.1:<ephemeral port>/` (the Strava app's callback domain is `localhost`), scopes `read,profile:read_all,activity:read_all`; a return without `activity:read_all` stores nothing. Secrets `StravaClientId`, `StravaClientSecret`, and `StravaRefreshToken` (vault only). Strava rotates the refresh token: always store the newest one.
- It reads the athlete, stats and zones into `strava_athlete`, every activity into `strava_activities` (the whole history on the first run, then the last 30 days again to catch edits and deletions), and the detail and streams of up to 30 pending activities per run, stopping when the read budget (`X-ReadRateLimit-*`) is near the limit. Names, summary and detail JSON, streams (GPS) and the athlete JSON are encrypted (`strava_activities.name|summary|detail`, `strava_streams.streams`, `strava_athlete.athlete|stats|zones`).
- **No test calls Strava or opens a browser**: tests use `StravaRig` (fake HTTP handler, fake clock, in-memory stores) and `FakeBrowser`. Never log or show a code, a token, the client secret, an activity name or a coordinate.

## Overview and alerts (T11)

- The rules are pure and live in `Mystats.Core/Alerts`: `AlertEvaluator.Evaluate(AlertInput, MystatsSettings, TimeProvider)` takes the overview records, the source statuses (their `LastSuccessAt` comes from `sync_runs`) and the effective intervals, and returns `AppAlert`s. The local day comes from the `TimeProvider`. `AlertTracker` tells a new alert from one already known (by `AppAlert.Key`).
- Thresholds are `MystatsSettings.Alerts` (`AlertSettings`): bills within 3 days, AI limit above 90%, certificate under 14 days, stale after 3 intervals, notifications on. A source that is off, not configured or that never reported raises nothing; in demonstration mode the data rules still read the synthetic data and the collector rules (sign in, stale) stay quiet.
- `AlertsViewModel` (App) reads the last overview of each area view model (`AreaViewModel<T>.Snapshot`, `Refreshed` event) and the hub statuses, shows the list in the bell beside the eye at the top right (a panel that also shows how each source is doing; the bell carries the count) and drives `IAlertSink` (the tray icon: red dot, count, balloon notification, no new package). It notifies only for keys not seen in the previous evaluation and never in demonstration mode.
- Every `AppAlert` carries an `Explanation` ("Por que o aviso: … O que fazer: …"): why it is on, with the threshold that fired it, and how it goes away. The bell panel shows it only after "Ver detalhes" is clicked (`AlertsViewModel.ToggleDetails`, kept per alert key across evaluations). Like the rest of the list it may name an institution, provider or site, never an amount.
- **The text of a notification names nothing**: no amount, no health value, no merchant, no institution, no site. `AppAlert.NotificationText` is one generic sentence per kind; several new alerts become "N alertas novos". The on-screen list may name an institution, provider or site, but never an amount.

## Spending rules

- **What counts as spending or income is decided by `MoneyFlow`** (`Mystats.Data/Overview`), never by `SpendingRules` or a category alone: it also needs the other side of the money, so give it every account and `MoneyFlow.EdgeDays` more on each side of the period, then filter.
- **The owner's corrections** (`finance_payee_rules`, `IPayeeRuleEditor`: category, yearly charge, whether it is a subscription and its encrypted name) are applied on read by `PayeeCategories`, before `MoneyFlow`; the stored transaction keeps what the provider sent. The payee is encrypted and never logged or printed. They are written by the app (Finance, "Corrigir gastos", and the question beside the subscriptions) or by the worker's `payee-rule` command, never by the MCP server. Details: `Docs/Finanças - coletor da Pluggy.md`.

## Wallet (Finance page)

- The Finance page has two sides, "Resumo" and "Carteira" (`FinanceViewModel.IsWalletOpen`). The wallet shows each credit card with the bill it asks for: the closed one or, without it, the open one as an estimate. The rules are pure (`WalletRules`, Core), the state is in `WalletViewModel` and the drawing in `WalletView`: what is left to pay, the wallet in front of the horizon and, under it, every bill and the balance of each account.
- **Without an Asaas key paying is a simulation**: no money moves and nothing is stored. It lives in `WalletViewModel` and is forgotten when a bill changes or the app closes. The bar at the top of the wallet always says which of the two it is ("Simulação: nada sai da conta", "Paga de verdade, pelo Asaas", "Teste do Asaas: nada é pago"). Demonstration mode always simulates.
- `FinanceOverview.CheckingAccounts` is `[JsonIgnore]`: the MCP server writes the overview as it is, and accounts have a tool and a permission of their own there.
- Movement is `Controls/Glide` (attached properties that take an element to where a binding says), `RollingNumber` and `Confetti`; all of them stand still when Windows shows no animations. The metal is painted at run time (`BrushedMetal`), no picture in the repository.

## Paying bills (Asaas)

- With an Asaas key in the vault the wallet pays card bills **with real money**, by Pix or boleto, from the balance of the owner's Asaas account. Details and the owner's setup: `Docs/Pagamentos - Asaas.md`.
- **The key lives only in the vault of the owner's PC** (`IPaymentKeyStore`, entry `AsaasKey`), never a `SecretKey`: no environment variable, never copied by `seed-secrets`. Only the app calls `AddMystatsPayments()`; nothing on the server can move money, and the MCP server has no tool for it.
- **Money moves in one place**, `PaymentSheetViewModel.ConfirmAsync`, after the owner pasted the code, saw who receives and how much, and clicked. The button is off while values are hidden. Nothing pays by itself, on a schedule or in a batch.
- **Only a closed bill is paid** (`WalletCard.IsClosed`): an open one still grows and its due date is a guess.
- **A bill is never paid twice** (`BillPaymentService`, Core): the payment is written to `finance_payments` before it is sent (no database, no payment), the unique index `billKey` accepts another one only after a payment that certainly took no money, no payment is ever retried, and an answer that did not come is `Unknown`, never "not paid". In `AsaasClient` only a clear refusal (4xx but 408 and 409) or a connection that was never made counts as "no money left". Keep every one of these rules, with its test.
- `finance_payments` never holds the code or who receives. Never log a code, a key, an amount or a message of the provider (`PaymentException` is for the screen only).
- **No test or session calls Asaas**, not even its test environment, and none makes a payment: tests use a fake handler, `FakePayer` and `FakePaymentStore`.

## Activity calendar

- The overview has a GitHub-style calendar: one rounded square per day of the last 53 weeks, coloured by AI tokens (orange) or by money spent (green), picked by two icons. Contract and pure rules (range, quartile intensity) in `Mystats.Core/Overview/Activity.cs`; `ActivityQuery` (Data) sums `ai_daily` and the transactions that count as spending (`MoneyFlow`). Only dates and amounts leave it; text is decrypted only when the owner corrected some category.
- `ActivityViewModel` reloads after every read of the AI and finance areas. While values are hidden, the spending calendar is replaced by a notice and its tooltips are masked.
- A fourth icon turns the card into the month's subscriptions (`SubscriptionsView`, `SubscriptionsViewModel`): a white desk calendar with an app icon on each charge day, the total still to pay and the list. `SubscriptionQuery` (Data) reads the transactions that count as spending, without installments; `SubscriptionRules` (Core) builds the one list that the screen and the MCP server's `finance_recurring` give. Amounts are masked while values are hidden.
- **The Calendar page** (`CalendarViewModel`, `CalendarView`, "Calendário" in the side menu) is the same desk calendar on a page of its own, with the other dates of the next three months (`AgendaViewModel.Dates`: bills, AI resets and renewals, certificates) as a dot on their day (`SubscriptionsViewModel.Mark`) and in a list beside the subscriptions. They are in no subscription total. The view model is one, so turning the month on one place turns it on the other.
- **No subscription is a guess.** Each has a name (`Subscription.Title`, "Assinatura Netflix") and a `SubscriptionSource`: the owner said so (`PayeeRule.Subscription`/`Name`), it is a service of `KnownServices`, or the bank files it as a plan and it comes back every month. What only looks like one goes to `SubscriptionOverview.ToConfirm`: the screen asks "É assinatura?", and until the answer it is in no total, no calendar and has no title. `KnownServices` is a list of what is popular, never of what the owner pays for.
- The sheet turns when the month changes (`PageCurl`), and stands still when Windows shows no animations. The brand symbols, in their own colors, are paths and gradients as code in `SubscriptionSymbols`, only from sources with a free license, each credited in `Docs/Símbolos das assinaturas.md`; a service without one gets its letter (`SubscriptionLook`). No picture in the repository.
- Beside the calendar, "Destaques" (`ActivityHighlights`, Core) fills the line: active days, current and longest streak, best day, last 30 days against the 30 before, average per active day, strongest weekday. A year with nothing shows one notice instead. Money goes through `DisplayState.Money`.
- Under the cards, "Próximos dias" (`AgendaRules`, Core; `AgendaViewModel`, App) lists the next 30 days from the overviews already read, beside the AI limits: bills (amount masked while values are hidden), AI weekly resets and plan renewals, certificate expiries, at most 6.

## Installer and updates (T12)

- `installer/Mystats.iss` installs per user (no admin) in `%LOCALAPPDATA%\Programs\Mystats`. It makes the Start menu shortcut and, unless the user unticks it, the desktop icon (`desktopicon` task; an update keeps the earlier choice). The version is never in the file: `installer/build.ps1 -Version x.y.z` passes `/DAppVersion=`, and the same number is stamped on the app with `-p:Version=`. The uninstaller never deletes `%LOCALAPPDATA%\Mystats`, the vault or the database by itself: an interactive uninstall asks (default No), a silent one keeps everything.
- `.github/workflows/release.yml` runs only on a `v*` tag pushed by the owner, builds the installer and creates the release **as a draft** with the installer and its `.sha256`. Only the `draft-release` job has `contents: write`; the only secret is `GITHUB_TOKEN`; actions are pinned by SHA. **No session creates tags or releases.** How to release: `Docs/Release.md`.
- Updates live in `Mystats.Core/Updates`: `GitHubReleases` reads the latest *published* release through the public API (no token, no telemetry; the repository is the public constant `GitHubReleases.DefaultRepository`), `Updater` checks at startup and every 24 h (unless `settings.updates.checkEnabled` is off, and then it never touches the network), downloads only after the user clicks "Atualizar", checks the SHA-256 and the owner's signature and only then runs the installer silently. A wrong hash or signature deletes the file and runs nothing.
- Installers do not pile up: `Updater` deletes its temporary folder at startup and again on each tick (at startup the installer that opened the app is still running, so its file is locked), and `SavedInstallers` deletes from the Downloads folder the `Mystats-Setup*.exe` of versions older than the running one, only when the file's own version resource says so. Never widen it to other names, to subfolders or to the running version.
- **Updates run only what the owner signed.** The owner signs each release on the PC with `installer/release-signing.cs` (ECDSA P-256; the private key, encrypted with a password, stays outside the repository and never reaches GitHub or CI) and uploads `Mystats-Setup.exe.sig` to the draft. The signature covers the version, the installer name and its SHA-256 (`ReleaseSignature`). The app carries the public key from `installer/release-signing.pub`, embedded in Core (`ReleaseSigningKey.Embedded`); the `Updater` offers only a release whose signature verifies and checks it again on the downloaded file. A build without the key never looks for updates; the release workflow only warns about it, and such a version is updated by hand. **No session creates, reads or rotates the signing key**; tests make their own key pairs.
- **Tests use a fake `HttpMessageHandler`**: no test calls GitHub, downloads a real installer or runs one.

## MCP server (T13)

- `Mystats.Mcp` serves `POST /mcp` (stateless streamable HTTP) and `GET /healthz`. Tools, variables, token generation and the security model: `Docs/MCP.md`.
- **Read-only, always.** Tools read through `ArchiveReader` (Data) and the `I*OverviewQuery` interfaces, never a repository write. Startup calls `DataKeyManager.InitializeReadOnlyAsync`, which refuses to run without the app's mark or with a missing or different key and never generates one. A test checks the database is unchanged after every tool runs.
- Secrets come only from the environment (`UnsupportedSecretVault`): `MYSTATS_MONGO_URI`, `MYSTATS_DATA_KEY`, `MYSTATS_MCP_TOKEN_SHA256` (the token's hash, never the token). Config is read in `Mystats.Core/Config/McpServerConfig.cs`.
- **Logs never carry data.** The MCP SDK logs whole messages at Debug/Trace, so `ModelContextProtocol`, `Microsoft.Extensions.AI`, `Microsoft.AspNetCore` and `MongoDB` are filtered to Warning; the access log (`Mystats.Mcp.Access`) keeps method, path, JSON-RPC method, tool name, status, duration and client. A test runs every tool at Trace and checks no seeded value reaches the log.
- **MCP permissions:** each client has an explicit tool allowlist for discovery and execution. The primary token defaults to mystats_status. See Docs/MCP.md.
- **Order of the pipeline:** forwarded headers (only from `MYSTATS_MCP_TRUSTED_PROXIES`), the access log (which never reads the body), the rate limiter (per IP, chained with a server-wide concurrency limit, `McpApp.MaxConcurrentRequests`), the token check, then `JsonRpcPeekMiddleware`, which reads at most 64 KB of an authorized body to find the JSON-RPC method and tool name. Nothing parses a body before the token check.
- **Memory:** tools read only what fits in an answer. `ArchiveReader.StravaActivitiesAsync` leaves out the raw JSON (summary and detail), and `ArchiveReader.HealthPointsAsync` streams one day at a time so `health_points` stops at `McpJson.MaxResultChars`.
- Strava answers never carry a place: the stored profile, stats, zones and activity JSON go out only through the allowlists of `StravaFields` (`JsonShape`), field by field, so a field Strava adds later stays out. No map, coordinates, city, state, country, time zone, description, club, photo, segment name or id, and no `latlng` stream; segment efforts keep only numbers. A new field is added to the allowlist on purpose, with a test.
- Besides the raw archive, the tools give what the screens show (`mystats_overview`, `mystats_alerts`, `mystats_agenda`, `mystats_activity`, the `*_overview` tools) and analyses that add up and compare periods (`finance_spending`, `finance_cashflow`, `finance_recurring`, `ai_usage_summary`, `health_sleep`, `health_summary`, `strava_totals`). They reuse the app's queries and pure rules (`MoneyFlow`, `AlertEvaluator`, `AgendaRules`, `SleepRules`, `TrainingRules`); source states come from `sync_runs` (`SourceStatusReader`) and intervals from `SourceDefaults` (Core), which the collectors also use.
- Results are written by `McpJson.WriteList`/`WriteFitted`, which cut a list from its end to stay under `McpJson.MaxResultChars` (Claude cuts tool results at about 150,000 characters) and set `truncated`.
- Prompts (`Guide/Prompts.cs`) only tell the assistant which tools to call; the guide resource `mystats://guia` (`Guide/guia.md`, embedded, plus the category table) explains the data. Keep both in step with the tools.
- A new tool goes in `src/Mystats.Mcp/Tools`, with `ReadOnly = true`, `Destructive = false`, `Idempotent = true`, `OpenWorld = false` and a `Title`, input checked by `ToolInput` (dates, `month`, range, limit, choices, text), lists capped and flagged `truncated`, written through `McpJson.WriteList`/`WriteFitted`, added to `ToolTests.AllTools` and `Docs/MCP.md`, and a test with fictitious data.

## Server worker (T14)

- `Mystats.Worker` runs the finance, health, Strava and sites collectors with the same `CollectorScheduler` (`HolderRole = "worker"`, `ApplyCollectionMode = false`). It never references `Sources.Ai`. Startup calls `DatabaseInitializer.InitializeExistingAsync`, which never generates a data key; a missing mark, a wrong key or `demoMode` stops it with exit code 1 and one safe log line. Details and the one-time steps: `Docs/Servidor.md`.
- **One runner per source.** The scheduler takes the source's lease (`ICollectorLeaseStore`, `collector_leases`) before each run and renews it while the run lasts. A lease held by another process skips the run: nothing is recorded and it is not a failure. App and worker both use it. Runs record their `Holder` (`app:<guid>` / `worker:<guid>`, never a machine name).
- **Remote collection mode** (`settings.collection.mode = Remote`): the app's scheduler runs only `ai` and `sites.sales`; `SchedulerCollectionControl` shows the other sources from `sync_runs` (`RemoteSourceStatus`), polled every minute.
- **Sign-out in remote mode** goes through the worker, which holds the tokens in use: the app writes a request to `sign_out_requests` (`ISignOutRequestStore`, `RemoteSignOut`, TTL 30 days; always in the owner's database, `MystatsDatabase.OwnerDatabase`, even in demonstration mode), the worker's `SignOutProcessor` takes the source lease under its own holder (`worker-sign-out:<guid>`), revokes at the provider, deletes the secret, checks the vault no longer has it and records `Revoked`, `Deleted`, `NothingStored` or `Failed`. The app waits for that answer (2 s polls, 2 minutes), then forgets its own copy, and its message says only what was confirmed. `IHealthAccount`/`IStravaAccount.SignOutAsync` return whether the provider confirmed the revocation.
- **Server vault.** `MYSTATS_VAULT=aws` selects `AwsSecretsManagerVault` (`Mystats.Vault.Aws`): one secret `mystats/<SecretKey>` per key, 5-minute read cache, writes as new versions, delete as a tombstone, errors that name only the key. Region and credentials come from the AWS chain, never from the repo. Selection is read in `Mystats.Core/Config/ServerConfig.cs`.
- **Settings** come from a mounted, read-only `settings.json` (`MYSTATS_SETTINGS_PATH`, `ReadOnlySettingsStore`), reloaded when it changes. It holds the site list and Pluggy Item IDs and is never committed.
- `seed-secrets` (Windows, owner only) copies the vault to AWS and prints key names and `copiado`/`ausente`, never values. **No test calls AWS**: the vault tests use a `DispatchProxy` fake of `IAmazonSecretsManager`.

## Cloud (T15)

- One EC2 instance (Graviton, Ubuntu 24.04) runs `compose.yaml` + `compose.mcp.yaml` + `compose.worker.yaml` + `compose.cloud.yaml` through `deploy/aws/mystats.sh` (installed as `mystats`). The stack is `deploy/aws/mystats.yaml` (CloudFormation); the steps are in `Docs/AWS.md`.
- **Nothing opens beyond what the plan allows:** 443 only to `McpAllowedCidr` and `McpAllowedCidr2` (Anthropic's two outbound ranges, `160.79.104.0/21` and `153.61.208.0/20`), 80 only for Caddy's Let's Encrypt HTTP-01 challenge and the redirect, no 22 (Session Manager). MongoDB stays on `127.0.0.1` and reaches the PC only through `tailscale serve`, with the tailnet policy letting only the PC reach the instance's `tcp:27017`.
- **Only the worker gets AWS credentials:** IMDSv2 with hop limit 1 and the worker on `network_mode: host`. The role holds AWS's minimal Session Manager actions (never `AmazonSSMManagedInstanceCore`), `GetSecretValue` on the sources' secrets only and `PutSecretValue` on the two refresh tokens only. The worker's vault (`AwsSecretsManagerVault.CreateForWorker`) is scoped to the same keys (`WorkerKeys`, `WorkerWritableKeys`; a test compares them with the template), so the data key and the MongoDB URI always come from the environment.
- **One MongoDB user per service:** `mystats up` creates or updates them from inside the mongo container (`mystats-worker`: readWrite; `mystats-mcp`: read; `mystats-app`, the PC through Tailscale: readWrite on the database and its `_demo` copy). Root only manages users. The passwords are random base64url (no URI escaping), checked by `mystats`.
- **The instance runs a reviewed commit:** the stack's `RepositoryCommit` and `mystats update <commit>` take a full SHA, never a branch or a tag. Images are pinned by digest (`mongo`, `caddy`, the .NET SDK and runtimes) and Dependabot (`.github/dependabot.yml`) proposes the updates against `dev`.
- **The MCP server trusts X-Forwarded-For only from Caddy:** Caddy has a fixed address on the `edge` network (`compose.cloud.yaml`), passed as `MYSTATS_MCP_TRUSTED_PROXIES`.
- Server values live in `/opt/mystats/config/.env` and `settings.json` on the instance, never in the repository; `deploy/aws/env.example` has names only. `TZ` is required (the PC time zone): every record's day is the local day.
- **Only MongoDB's files go on the data volume** (`/data/mongo`, the one with daily snapshots). Docker's data root stays on the root disk, because it keeps each container's environment (the data key, the passwords); Docker still requires the data volume mounted. `bootstrap.sh` never formats a disk that has a file system. Lint the scripts with `shellcheck` and the template with `cfn-lint` after a change.
