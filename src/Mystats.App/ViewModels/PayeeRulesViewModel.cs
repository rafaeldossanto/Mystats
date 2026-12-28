using Mystats.App.Formatting;
using Mystats.Core.Overview;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>A payee to pick.</summary>
/// <param name="Name">The payee, as the bank wrote it.</param>
/// <param name="Text">What the list shows: the payee, its category and its last charge.</param>
public sealed record PayeeChoice(string Name, string Text);

/// <summary>A category to pick.</summary>
/// <param name="Name">The provider's name, or <c>null</c> to keep the bank's category.</param>
/// <param name="Text">The Portuguese label.</param>
public sealed record CategoryChoice(string? Name, string Text);

/// <summary>Whether a payee is a subscription, to pick.</summary>
/// <param name="Value">The answer, or <c>null</c> to let the app tell.</param>
/// <param name="Text">What the list shows.</param>
public sealed record SubscriptionChoice(bool? Value, string Text);

/// <summary>A rule already made.</summary>
/// <param name="Payee">The payee.</param>
/// <param name="Detail">What was said about it.</param>
public sealed record PayeeRuleRow(string Payee, string Detail);

/// <summary>
/// "Corrigir gastos", in the Finance page: the owner gives a payee the right category, says it charges once a year or whether it
/// is a subscription and what it is called, and it is remembered. The payees are read only when the owner opens it. Nothing is shown while values are hidden: a payee says
/// where the owner spends. All members assume the UI thread.
/// </summary>
public sealed partial class PayeeRulesViewModel : ObservableObject
{
    private static readonly CategoryChoice KeepCategory = new(null, "A categoria do banco");

    private readonly IPayeeRuleEditor _editor;
    private IReadOnlyList<PayeeRule> _known = [];

    /// <summary>Creates the editor.</summary>
    public PayeeRulesViewModel(IPayeeRuleEditor editor)
    {
        _editor = editor;
        _selectedCategory = KeepCategory;
        _selectedSubscription = SubscriptionChoices[0];
        Categories =
        [
            KeepCategory,
            .. FinanceCategories.KnownLabels.Values
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Create(PtBr.Culture, ignoreCase: true))
                .Select(label => new CategoryChoice(FinanceCategories.Find(label), label)),
        ];
    }

    /// <summary>Raised after a rule was stored or removed: the spending changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The categories to pick, the bank's own first.</summary>
    public IReadOnlyList<CategoryChoice> Categories { get; }

    /// <summary>The answers to "is it a subscription?", the app's own first.</summary>
    public IReadOnlyList<SubscriptionChoice> SubscriptionChoices { get; } =
        [new(null, "O Mystats decide"), new(true, "É assinatura"), new(false, "Não é assinatura")];

    /// <summary>Whether the editor is open.</summary>
    [ObservableProperty]
    private bool _isOpen;

    /// <summary>The payees of the last months, the latest first.</summary>
    [ObservableProperty]
    private IReadOnlyList<PayeeChoice> _payees = [];

    /// <summary>The payee being corrected.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private PayeeChoice? _selectedPayee;

    /// <summary>The category to use for it.</summary>
    [ObservableProperty]
    private CategoryChoice _selectedCategory;

    /// <summary>Whether it charges once a year.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasName))]
    private bool _isAnnual;

    /// <summary>Whether it is a subscription.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasName))]
    private SubscriptionChoice _selectedSubscription;

    /// <summary>What the owner calls the subscription; empty to use the app's name.</summary>
    [ObservableProperty]
    private string _subscriptionName = string.Empty;

    /// <summary>Whether a name can be given: it is a subscription, or it charges once a year.</summary>
    public bool HasName => SelectedSubscription.Value ?? IsAnnual;

    /// <summary>The rules already made.</summary>
    [ObservableProperty]
    private IReadOnlyList<PayeeRuleRow> _rules = [];

    /// <summary>What happened with the last action, or empty. Never carries data.</summary>
    [ObservableProperty]
    private string _message = string.Empty;

    // What was already said about the payee is where the owner starts from.
    partial void OnSelectedPayeeChanged(PayeeChoice? value)
    {
        PayeeRule? rule = value is null ? null : _known.FirstOrDefault(r => r.Key == Core.Overview.Payees.Key(value.Name));
        SelectedCategory = CategoryOf(rule);
        IsAnnual = rule?.Annual == true;
        SelectedSubscription = SubscriptionChoices.First(c => c.Value == rule?.Subscription);
        SubscriptionName = rule?.Name ?? string.Empty;
    }

    /// <summary>Opens the editor, reading the payees, or closes it.</summary>
    [RelayCommand]
    private async Task ToggleAsync()
    {
        Message = string.Empty;
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            await TryAsync(LoadAsync, "Não foi possível ler os estabelecimentos.");
        }
    }

    private bool CanSave => SelectedPayee is not null;

    /// <summary>Stores what was picked for the payee.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (SelectedPayee is not { } payee)
        {
            return;
        }

        var rule = new PayeeRule(payee.Name, SelectedCategory.Name, IsAnnual, SelectedSubscription.Value, HasName ? Named(SubscriptionName) : null);
        if (rule.SaysNothing && !_known.Any(r => r.Key == rule.Key))
        {
            Message = "Escolha uma categoria, marque como anual ou diga se é assinatura.";
            return;
        }

        await ApplyAsync(() => _editor.SaveAsync(rule), "Salvo. Vale para os gastos passados e os próximos.");
    }

    /// <summary>Forgets a rule.</summary>
    [RelayCommand]
    private Task RemoveAsync(PayeeRuleRow row) =>
        ApplyAsync(() => _editor.RemoveAsync(row.Payee), "Removido. Volta a valer o que o banco diz.");

    /// <summary>
    /// Stores the answer the owner gave beside the subscriptions. The category and the yearly mark of the payee stay.
    /// Returns whether it was stored.
    /// </summary>
    /// <param name="payee">The payee, as the bank wrote it.</param>
    /// <param name="isSubscription">The answer.</param>
    /// <param name="name">What to call it, or empty.</param>
    public async Task<bool> SaySubscriptionAsync(string payee, bool isSubscription, string? name)
    {
        string before = Message;
        bool stored = await TryAsync(
            async () =>
            {
                string key = Core.Overview.Payees.Key(payee);
                PayeeRule? rule = (await _editor.GetAsync()).Rules.FirstOrDefault(r => r.Key == key);
                await _editor.SaveAsync(new PayeeRule(payee, rule?.Category, rule?.Annual == true, isSubscription, isSubscription ? Named(name) : null));
            },
            before);
        if (stored)
        {
            Changed?.Invoke(this, EventArgs.Empty);
            if (IsOpen)
            {
                await TryAsync(LoadAsync, "Não foi possível ler os estabelecimentos.");
            }
        }

        return stored;
    }

    private static string? Named(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private async Task ApplyAsync(Func<Task> change, string done)
    {
        if (!await TryAsync(change, "Não foi possível salvar."))
        {
            return;
        }

        Message = done;
        Changed?.Invoke(this, EventArgs.Empty);
        await TryAsync(LoadAsync, "Salvo, mas não foi possível reler os estabelecimentos.");
    }

    private async Task LoadAsync()
    {
        PayeeRuleBook book = await _editor.GetAsync();
        _known = book.Rules;
        SelectedPayee = null;
        Payees = book.Payees
            .Select(p => new PayeeChoice(p.Name, $"{p.Name} · {FinanceCategories.Label(p.Category)} · {PtBr.Money(p.LastAmount)} em {PtBr.ShortDay(p.LastDay)}"))
            .ToList();
        Rules = book.Rules.Select(r => new PayeeRuleRow(r.Payee, Describe(r))).ToList();
    }

    // The message of the failure is dropped on purpose: it can name hosts or hold data.
    private async Task<bool> TryAsync(Func<Task> action, string failure)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Message = failure;
            return false;
        }
    }

    private CategoryChoice CategoryOf(PayeeRule? rule) =>
        rule?.Category is { } name ? Categories.FirstOrDefault(c => c.Text == FinanceCategories.Label(name)) ?? KeepCategory : KeepCategory;

    private static string Describe(PayeeRule rule)
    {
        string?[] parts =
        [
            rule.Category is null ? null : FinanceCategories.Label(rule.Category),
            rule.Annual ? "cobrança anual" : null,
            rule.Subscription switch
            {
                true => rule.Name is null ? "é assinatura" : $"Assinatura {rule.Name}",
                false => "não é assinatura",
                null => rule.Name is null ? null : $"Assinatura {rule.Name}",
            },
        ];
        return string.Join(" · ", parts.Where(p => p is not null));
    }
}
