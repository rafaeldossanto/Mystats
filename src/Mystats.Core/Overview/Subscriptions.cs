using Mystats.Core.Collection;

namespace Mystats.Core.Overview;

/// <summary>Reads the subscriptions found in the transactions. Reads only MongoDB.</summary>
public interface ISubscriptionQuery
{
    /// <summary>Builds the list for today (local day).</summary>
    Task<SubscriptionOverview> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>One charge of a subscription.</summary>
/// <param name="Day">The local day, <c>yyyy-MM-dd</c>.</param>
/// <param name="Amount">The positive amount.</param>
public sealed record SubscriptionCharge(string Day, decimal Amount);

/// <summary>How it is known that a payee is a subscription.</summary>
public enum SubscriptionSource
{
    /// <summary>The owner said so (<see cref="PayeeRule.Subscription"/>, or a yearly charge).</summary>
    Owner,

    /// <summary>It is a service known by name (<see cref="KnownServices"/>).</summary>
    Service,

    /// <summary>The bank files it as a plan (streaming, internet, gym) and it comes back every month.</summary>
    Category,

    /// <summary>It only looks like one: it comes back every month at the same price. The owner has to say.</summary>
    Guess,
}

/// <summary>Something the owner pays for month after month, or once a year.</summary>
/// <param name="Id">Tells it from the others: the payee's key, plus the price when one payee charges several.</param>
/// <param name="Service">The known service it is (<see cref="KnownService.Id"/>), or <c>null</c>.</param>
/// <param name="Name">What it is called: what the owner said, the service or the payee without what the bank writes around it.</param>
/// <param name="Payee">The payee of the last charge as the bank wrote it, to say something about it (<see cref="PayeeRule"/>).</param>
/// <param name="Source">How it is known to be one.</param>
/// <param name="Category">The category of the last charge, when known.</param>
/// <param name="Annual">Whether it charges once a year (the owner said so).</param>
/// <param name="BillingDay">The day of the month it charges on, 1 to 31.</param>
/// <param name="Amount">The last amount charged, which is what the next charge is expected to be.</param>
/// <param name="NextDay">The next charge expected, <c>yyyy-MM-dd</c>. It can be a few days ago when the bank has not shown it yet.</param>
/// <param name="Charges">What was charged, oldest first.</param>
public sealed record Subscription(
    string Id,
    string? Service,
    string Name,
    string Payee,
    SubscriptionSource Source,
    string? Category,
    bool Annual,
    int BillingDay,
    decimal Amount,
    string NextDay,
    IReadOnlyList<SubscriptionCharge> Charges)
{
    /// <summary>What it is, in full: <c>Assinatura Netflix</c>.</summary>
    public string Title => $"Assinatura {Name}";

    /// <summary>What it costs per month: a twelfth of an annual one.</summary>
    public decimal MonthlyAmount => Annual ? Math.Round(Amount / 12, 2) : Amount;
}

/// <summary>The subscriptions that are still charging.</summary>
/// <param name="Today">The local day it was read.</param>
/// <param name="Items">The subscriptions, by the day of the month. None of them is a guess.</param>
public sealed record SubscriptionOverview(string Today, IReadOnlyList<Subscription> Items)
{
    /// <summary>What only looks like a subscription, one per payee, for the owner to say. It counts nowhere until then.</summary>
    public IReadOnlyList<Subscription> ToConfirm { get; init; } = [];

    /// <summary>What all of them cost per month.</summary>
    public decimal MonthlyTotal => Items.Sum(s => s.MonthlyAmount);
}

/// <summary>A subscription on a day of the calendar.</summary>
/// <param name="Subscription">Which one.</param>
/// <param name="Day">The day it was charged or is expected, <c>yyyy-MM-dd</c>.</param>
/// <param name="Amount">What was charged, or what is expected.</param>
/// <param name="IsPaid">Whether the charge is already in the transactions.</param>
public sealed record SubscriptionEvent(Subscription Subscription, string Day, decimal Amount, bool IsPaid);

/// <summary>
/// Finds the subscriptions among the spending and lays them on a month. An estimate by the names, days and amounts of the
/// transactions: no bank says "this is a subscription". Pure: same charges and day, same result.
/// </summary>
public static class SubscriptionRules
{
    /// <summary>How far back the charges are read, in days: an annual one needs more than a year.</summary>
    public const int HistoryDays = FinanceAnalysis.AnnualDays;

    /// <summary>How far ahead the calendar goes, in months.</summary>
    public const int MonthsAhead = 12;

    /// <summary>A monthly charge this many days old did not come back: it was cancelled.</summary>
    private const int StaleDays = 45;

    /// <summary>The months a payee has to charge in, when nothing else says it is a subscription.</summary>
    private const int MonthsNeeded = 3;

    /// <summary>The same for a known service or a category of subscriptions.</summary>
    private const int MonthsNeededWhenLikely = 2;

    // Money that also leaves every month and is not a subscription: debts, the house, taxes, fees, and what is bought over and over.
    private static readonly HashSet<string> NeverCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "loans and financing", "loans", "financing", "interests charged", "legal obligations",
        "housing", "rent", "utilities", "water", "electricity", "gas", "urban land and building tax",
        "taxes", "income taxes", "taxes on investments", "tax on financial operations",
        "bank fees", "account fees", "wire transfer fees", "credit card fees", "late payment and overdraft costs",
        "groceries", "eating out", "food delivery", "food and drinks", "pharmacy", "gas stations", "parking",
        "tolls and in vehicle payment", "taxi and ride-hailing", "public transportation", "bus tickets",
        "gambling", "lottery", "online bet", "vehicle ownership taxes and fees", "traffic tickets",
        "clothing", "sports goods", "electronics", // the same price for some months: a purchase in installments the bank did not say was one
    };

    private static readonly HashSet<string> LikelyCategories = new(StringComparer.OrdinalIgnoreCase)
    {
        "digital services", "video streaming", "music streaming", "telecommunications", "internet", "mobile", "tv",
        "gyms and fitness centers", "online courses", "gaming",
    };

    /// <summary>
    /// The subscriptions still charging, by the day of the month and then by name, and apart from them what only looks like one.
    /// What the owner said comes first, then the services known by name, then the bank's category. The rest is a guess.
    /// </summary>
    /// <param name="charges">The spending of the last <see cref="HistoryDays"/> days, without purchases in installments.</param>
    /// <param name="rules">What the owner said about the payees.</param>
    /// <param name="today">The local day.</param>
    public static SubscriptionOverview Find(IEnumerable<Charge> charges, IEnumerable<PayeeRule> rules, string today)
    {
        ArgumentNullException.ThrowIfNull(charges);
        ArgumentNullException.ThrowIfNull(rules);
        Dictionary<string, PayeeRule> said = rules.DistinctBy(r => r.Key, StringComparer.Ordinal).ToDictionary(r => r.Key, StringComparer.Ordinal);
        List<Charge> all = charges.Where(c => c.Amount > 0 && string.CompareOrdinal(c.Day, today) <= 0).ToList();
        var found = new List<Subscription>();
        foreach (IGrouping<string, Charge> payee in all.GroupBy(c => Payees.Key(c.Label), StringComparer.Ordinal).Where(g => g.Key.Length > 0))
        {
            PayeeRule? rule = said.GetValueOrDefault(payee.Key);
            if (rule is not { Annual: true } and not { Subscription: false })
            {
                found.AddRange(Monthly(payee.Key, payee.OrderBy(c => c.Day, StringComparer.Ordinal).ToList(), rule, today));
            }
        }

        HashSet<string> annual = said.Values.Where(r => r.Annual && r.Subscription != false).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);
        found.AddRange(FinanceAnalysis.Annual(all, annual, today).Where(r => r.Active).Select(r => Yearly(r, all, said)));
        List<Subscription> sorted = found
            .OrderBy(s => s.BillingDay)
            .ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
        return new SubscriptionOverview(today, sorted.Where(s => s.Source != SubscriptionSource.Guess).ToList())
        {
            ToConfirm = sorted.Where(s => s.Source == SubscriptionSource.Guess).DistinctBy(s => Payees.Key(s.Payee), StringComparer.Ordinal).ToList(),
        };
    }

    /// <summary>
    /// What a month has: the charges already made and, from this month on, those expected. By day, the paid ones first.
    /// </summary>
    public static IReadOnlyList<SubscriptionEvent> Month(SubscriptionOverview overview, DateOnly month)
    {
        ArgumentNullException.ThrowIfNull(overview);
        var first = new DateOnly(month.Year, month.Month, 1);
        string key = DayKey.ToText(first)[..7];
        var events = new List<SubscriptionEvent>();
        foreach (Subscription item in overview.Items)
        {
            events.AddRange(item.Charges
                .Where(c => c.Day[..7] == key)
                .Select(c => new SubscriptionEvent(item, c.Day, c.Amount, true)));

            DateOnly next = DayKey.Parse(item.NextDay);
            int ahead = MonthsBetween(next, first);
            if (ahead >= 0 && (!item.Annual || ahead % 12 == 0))
            {
                events.Add(new SubscriptionEvent(item, DayKey.ToText(OnDay(first, item.BillingDay)), item.Amount, false));
            }
        }

        return events
            .OrderBy(e => e.Day, StringComparer.Ordinal)
            .ThenByDescending(e => e.IsPaid)
            .ThenBy(e => e.Subscription.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Subscription.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static IEnumerable<Subscription> Monthly(string key, List<Charge> charges, PayeeRule? rule, string today)
    {
        string? category = charges[^1].Category?.Trim();
        KnownService? service = KnownServices.Find(key);

        // Money sent to a person can carry the name of a service: it is only a guess.
        bool sent = category is not null && FinanceCategories.IsTransfer(category);
        SubscriptionSource source = rule?.Subscription == true ? SubscriptionSource.Owner
            : service is not null ? (sent ? SubscriptionSource.Guess : SubscriptionSource.Service)
            : category is not null && LikelyCategories.Contains(category) ? SubscriptionSource.Category
            : SubscriptionSource.Guess;
        if (source == SubscriptionSource.Guess && service is null && (sent || (category is not null && NeverCategories.Contains(category))))
        {
            yield break;
        }

        List<List<Charge>> plans = Plans(charges, source == SubscriptionSource.Guess && service is null ? MonthsNeeded : MonthsNeededWhenLikely);
        bool isCertain = source == SubscriptionSource.Owner || (source == SubscriptionSource.Service && service!.Kind == ServiceKind.Plan);
        if (isCertain && plans.Sum(p => p.Count) < (source == SubscriptionSource.Owner ? charges.Count : 1))
        {
            plans = [charges]; // no pattern is needed: the first charge is enough, and so is a bill that varies
        }

        // A bill comes once a month, and its amount can change every time.
        bool isBill = source == SubscriptionSource.Category || (source == SubscriptionSource.Service && service!.Kind == ServiceKind.Bill);
        if (plans.Count == 0 && isBill && IsMonthly(charges, MonthsNeeded) && charges.DistinctBy(c => c.Day[..7]).Count() == charges.Count)
        {
            plans = [charges];
        }

        string name = rule?.Name ?? service?.Name ?? Payees.ShortName(charges[^1].Label);
        foreach (List<Charge> plan in plans)
        {
            string id = plans.Count == 1 ? key : $"{key}|{plan[^1].Amount.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            if (Build(id, name, service, source, plan, today) is { } subscription)
            {
                yield return subscription;
            }
        }
    }

    /// <summary>The charges of each plan of a payee: one, even if its price went up along the way, or one per price in an app store.</summary>
    private static List<List<Charge>> Plans(List<Charge> charges, int monthsNeeded) =>
        IsMonthly(charges, monthsNeeded) && PriceLevels(charges) <= 2 ? [charges] : ByPrice(charges).Where(p => IsMonthly(p, monthsNeeded)).ToList();

    private static Subscription? Build(string id, string name, KnownService? service, SubscriptionSource source, List<Charge> charges, string today)
    {
        Charge last = charges[^1];
        DateOnly lastDay = DayKey.Parse(last.Day);
        if (DayKey.Parse(today).DayNumber - lastDay.DayNumber > StaleDays)
        {
            return null;
        }

        int billingDay = BillingDay(charges);
        return new Subscription(
            id,
            service?.Id,
            name,
            last.Label.Trim(),
            source,
            last.Category,
            false,
            billingDay,
            last.Amount,
            DayKey.ToText(OnDay(Cycle(lastDay, billingDay).AddMonths(1), billingDay)),
            charges.Select(c => new SubscriptionCharge(c.Day, c.Amount)).ToList());
    }

    /// <summary>The day of the month it charges on. A change of plan can bring another day: then the new one counts from its first charge.</summary>
    private static int BillingDay(List<Charge> charges)
    {
        int start = charges.Count - 1;
        while (start > 0 && IsSamePrice(charges[start - 1].Amount, charges[^1].Amount))
        {
            start--;
        }

        if (start == 0)
        {
            return UsualDay(charges);
        }

        // A dearer price on the usual day, or a little late, is the same plan. Earlier than the bank ever is, or far from it, is a new one.
        int before = UsualDay(charges.Take(start).ToList());
        DateOnly first = DayKey.Parse(charges[start].Day);
        int late = first.DayNumber - OnDay(Cycle(first, before), before).DayNumber;
        return late is >= -1 and <= 3 ? UsualDay(charges) : UsualDay(charges.Skip(start).ToList());
    }

    /// <summary>The day most charges fit. The 30th of a short month fits a plan of the 31st, and the latest charge wins a tie.</summary>
    private static int UsualDay(List<Charge> charges)
    {
        List<DateOnly> days = charges.Select(c => DayKey.Parse(c.Day)).ToList();
        return days
            .Select(d => d.Day)
            .Distinct()
            .OrderByDescending(day => days.Count(d => OnDay(d, day) == d))
            .ThenByDescending(day => days.FindLastIndex(d => d.Day == day))
            .First();
    }

    /// <summary>The month a charge was for: one of the 1st may arrive on the 30th, one of the 30th on the 1st.</summary>
    private static DateOnly Cycle(DateOnly charged, int billingDay) => new[] { -1, 0, 1 }
        .Select(new DateOnly(charged.Year, charged.Month, 1).AddMonths)
        .MinBy(m => Math.Abs(OnDay(m, billingDay).DayNumber - charged.DayNumber));

    private static Subscription Yearly(RecurringCharge charge, List<Charge> all, Dictionary<string, PayeeRule> said)
    {
        string key = Payees.Key(charge.Label);
        KnownService? service = KnownServices.Find(key);
        return new Subscription(
            key,
            service?.Id,
            said[key].Name ?? service?.Name ?? Payees.ShortName(charge.Label),
            charge.Label,
            SubscriptionSource.Owner,
            charge.Category,
            true,
            DayKey.Parse(charge.LastDay).Day,
            charge.LastAmount,
            charge.NextExpectedDay ?? DayKey.ToText(DayKey.Parse(charge.LastDay).AddYears(1)),
            all.Where(c => c.Amount * 2 >= charge.MaxAmount && Payees.Key(c.Label) == key)
                .OrderBy(c => c.Day, StringComparer.Ordinal)
                .Select(c => new SubscriptionCharge(c.Day, c.Amount))
                .ToList());
    }

    /// <summary>About once a month, in enough months. One more is fine: the charge of the 1st that came on the 30th.</summary>
    private static bool IsMonthly(List<Charge> charges, int monthsNeeded)
    {
        int months = charges.Select(c => c.Day[..7]).Distinct(StringComparer.Ordinal).Count();
        if (months < monthsNeeded || charges.Count > (months * 1.25) + 1)
        {
            return false;
        }

        List<int> gaps = charges.Zip(charges.Skip(1), (a, b) => DayKey.Parse(b.Day).DayNumber - DayKey.Parse(a.Day).DayNumber).Order().ToList();
        return gaps[gaps.Count / 2] is >= 25 and <= 35;
    }

    /// <summary>How many times the price settled on another value, plus one. Within 10% it is the same price (a plan in dollars).</summary>
    private static int PriceLevels(List<Charge> charges)
    {
        int levels = 1;
        decimal level = charges[0].Amount;
        foreach (Charge charge in charges.Skip(1))
        {
            if (!IsSamePrice(charge.Amount, level))
            {
                levels++;
                level = charge.Amount;
            }
        }

        return levels;
    }

    private static IEnumerable<List<Charge>> ByPrice(List<Charge> charges)
    {
        var groups = new List<List<Charge>>();
        foreach (Charge charge in charges)
        {
            List<Charge>? group = groups.Find(g => IsSamePrice(charge.Amount, g[^1].Amount));
            if (group is null)
            {
                groups.Add([charge]);
            }
            else
            {
                group.Add(charge);
            }
        }

        return groups;
    }

    private static bool IsSamePrice(decimal amount, decimal price) => Math.Abs(amount - price) <= price * 0.1m;

    private static DateOnly OnDay(DateOnly month, int day) =>
        new(month.Year, month.Month, Math.Min(day, DateTime.DaysInMonth(month.Year, month.Month)));

    private static int MonthsBetween(DateOnly from, DateOnly to) => ((to.Year - from.Year) * 12) + to.Month - from.Month;
}

/// <summary>What a known service charges for.</summary>
public enum ServiceKind
{
    /// <summary>Only a plan is written with these words, so one charge is enough.</summary>
    Plan,

    /// <summary>It also sells other things: only what comes back every month at the same price is a subscription.</summary>
    Store,

    /// <summary>A phone or internet carrier: one bill a month, whose amount can vary.</summary>
    Bill,
}

/// <summary>A service the app knows by name.</summary>
/// <param name="Id">Its id, which also picks its icon.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Kind">What it charges for.</param>
/// <param name="Words">How a bank statement writes it, folded as <see cref="Payees.Key"/> does.</param>
public sealed record KnownService(string Id, string Name, ServiceKind Kind, params string[] Words);

/// <summary>
/// Services that charge by the month, to call "NETFLIX.COM SAO PAULO" Netflix and to give it its icon. A list of what is popular,
/// not of what anybody pays for.
/// </summary>
public static class KnownServices
{
    /// <summary>
    /// The services. The first one that fits wins, so the narrow names come before the wide ones, and the words that only a plan
    /// has before the others of the same service.
    /// </summary>
    public static IReadOnlyList<KnownService> All { get; } =
    [
        Plan("netflix", "Netflix", "netflix"),
        Plan("spotify", "Spotify", "spotify"),
        Plan("youtube", "YouTube Premium", "youtubepremium", "youtube premium"),
        Store("youtube", "YouTube Premium", "youtube"),
        Plan("google-one", "Google One", "google one", "googleone", "google storage"),
        Plan("gemini", "Google AI", "google ai", "gemini"),
        Store("google", "Google", "google"),
        Plan("icloud", "iCloud+", "icloud"),
        Store("apple", "Apple", "apple com", "applecombill", "apple services"),
        Plan("claude", "Claude", "claude", "claude ai"),
        Store("claude", "Claude", "anthropic"),
        Plan("chatgpt", "ChatGPT", "chatgpt"),
        Store("chatgpt", "ChatGPT", "openai"),
        Store("cursor", "Cursor", "cursor ai", "cursor usage", "cursor com"),
        Plan("perplexity", "Perplexity", "perplexity"),
        Store("github", "GitHub", "github"),
        Plan("notion", "Notion", "notion"),
        Plan("figma", "Figma", "figma"),
        Plan("canva", "Canva", "canva"),
        Plan("adobe", "Adobe", "adobe"),
        Plan("dropbox", "Dropbox", "dropbox"),
        Store("microsoft", "Microsoft 365", "microsoft"),
        Plan("disney", "Disney+", "disney plus", "disneyplus"),
        Store("disney", "Disney+", "disney"),
        Plan("hbo-max", "HBO Max", "hbo max", "hbomax", "help hbomax com"),
        Plan("prime", "Amazon Prime", "amazon prime", "amazonprime", "amazonprimebr"),
        Store("prime", "Amazon Prime", "prime video", "primevideo"),
        Plan("globoplay", "Globoplay", "globoplay"),
        Plan("crunchyroll", "Crunchyroll", "crunchyroll"),
        Store("paramount", "Paramount+", "paramount"),
        Plan("deezer", "Deezer", "deezer"),
        Store("twitch", "Twitch", "twitch"),
        Store("discord", "Discord", "discord"),
        Store("playstation", "PlayStation", "playstation"),
        Store("x", "X Premium", "x corp", "twitter"),
        Plan("strava", "Strava", "strava"),
        Plan("duolingo", "Duolingo", "duolingo"),
        Plan("wellhub", "Wellhub", "wellhub", "gympass"),
        Plan("totalpass", "TotalPass", "totalpass", "total pass"),
        Plan("smart-fit", "Smart Fit", "smart fit", "smartfit"),
        Bill("vivo", "Vivo", "vivo"),
        Bill("claro", "Claro", "claro"),
        Bill("tim", "TIM", "tim"),
        Bill("oi", "Oi Fibra", "oi fibra", "oi s a"),
        Bill("sky", "SKY", "sky servicos", "sky brasil"),
        Bill("starlink", "Starlink", "starlink"),
        Bill("algar", "Algar", "algar telecom"),
        Bill("brisanet", "Brisanet", "brisanet"),
        Bill("desktop", "Desktop Internet", "desktop s a", "desktop internet"),
        Bill("unifique", "Unifique", "unifique"),
        Bill("vero", "Vero Internet", "vero internet", "vero s a"),
    ];

    private static KnownService Plan(string id, string name, params string[] words) => new(id, name, ServiceKind.Plan, words);

    private static KnownService Store(string id, string name, params string[] words) => new(id, name, ServiceKind.Store, words);

    private static KnownService Bill(string id, string name, params string[] words) => new(id, name, ServiceKind.Bill, words);

    /// <summary>The service behind a payee's key (<see cref="Payees.Key"/>), or <c>null</c>: its words, whole and in order.</summary>
    public static KnownService? Find(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        string padded = $" {key} ";
        return All.FirstOrDefault(s => s.Words.Any(w => padded.Contains($" {w} ", StringComparison.Ordinal)));
    }
}
