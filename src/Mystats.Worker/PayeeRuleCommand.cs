using Mystats.Core.Config;
using Mystats.Core.Overview;
using Mystats.Core.Security;
using Mystats.Data;
using MongoDB.Driver;

namespace Mystats.Worker;

/// <summary>
/// <c>payee-rule</c>: writes on the server what the owner says about a payee (the right category, a yearly charge, whether it is
/// a subscription), for when the app is not connected to the server's database. The payee and the subscription's name come from
/// the standard input, so they are in no command line, and they are never printed.
/// </summary>
public static class PayeeRuleCommand
{
    /// <summary>Option with the category: the provider's name or the Portuguese label.</summary>
    public const string CategoryOption = "--category";

    /// <summary>Option that marks the payee as charging once a year.</summary>
    public const string AnnualOption = "--annual";

    /// <summary>Option that says the payee is a subscription. Its name can come in a second line of the standard input.</summary>
    public const string SubscriptionOption = "--subscription";

    /// <summary>Option that says it is not one.</summary>
    public const string NotSubscriptionOption = "--not-subscription";

    private const string Usage =
        "Uso: payee-rule set [--category <categoria>] [--annual] [--subscription | --not-subscription] | payee-rule remove " +
        "(o estabelecimento vem pela entrada padrão e, com --subscription, o nome da assinatura na linha seguinte)";

    /// <summary>What the options ask for.</summary>
    /// <param name="Remove">Forget the rule instead of writing it.</param>
    /// <param name="Category">The provider's name of the category, or <c>null</c> when it was not given.</param>
    /// <param name="Annual">Whether to mark it as annual.</param>
    /// <param name="Subscription">Whether it is a subscription, or <c>null</c> when it was not said.</param>
    /// <param name="Name">What to call the subscription, or <c>null</c>.</param>
    public sealed record Request(bool Remove, string? Category, bool Annual, bool? Subscription = null, string? Name = null);

    /// <summary>Parses the options. Returns <c>null</c> when they are invalid, or when the category is not known.</summary>
    public static Request? Parse(IReadOnlyList<string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options is ["remove"])
        {
            return new Request(true, null, false);
        }

        if (options.Count < 2 || options[0] != "set")
        {
            return null;
        }

        string? category = null;
        bool annual = false;
        bool? subscription = null;
        for (int i = 1; i < options.Count; i++)
        {
            if (options[i] == AnnualOption)
            {
                annual = true;
            }
            else if (options[i] is SubscriptionOption or NotSubscriptionOption && subscription is null)
            {
                subscription = options[i] == SubscriptionOption;
            }
            else if (options[i] == CategoryOption && i + 1 < options.Count && FinanceCategories.Find(options[i + 1]) is { } found)
            {
                category = found;
                i++;
            }
            else
            {
                return null;
            }
        }

        return new Request(false, category, annual, subscription);
    }

    /// <summary>Runs the command. Returns the exit code.</summary>
    /// <param name="options">The options after <c>payee-rule</c>.</param>
    /// <param name="input">Where the payee is read from, one line.</param>
    /// <param name="output">Where the outcome is written, without the payee.</param>
    /// <param name="environment">The environment to read (tests pass a fake); the process environment by default.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> options, TextReader input, TextWriter output, IEnvironmentVariables? environment = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (Parse(options) is not { } request)
        {
            await output.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        string payee = (await input.ReadLineAsync(cancellationToken).ConfigureAwait(false))?.Trim() ?? "";
        if (Payees.Key(payee).Length == 0)
        {
            await output.WriteLineAsync("Informe o estabelecimento pela entrada padrão, como o app ou o MCP mostra.").ConfigureAwait(false);
            return 2;
        }

        if (request.Subscription == true)
        {
            string? name = (await input.ReadLineAsync(cancellationToken).ConfigureAwait(false))?.Trim();
            request = request with { Name = string.IsNullOrEmpty(name) ? null : name };
        }

        try
        {
            // The worker's own services, without starting its collectors.
            using IHost host = WorkerApp.CreateBuilder([], environment).Build();
            if (host.Services.GetRequiredService<ReadOnlySettingsStore>().Current.DemoMode)
            {
                await output.WriteLineAsync("As configurações do worker estão no modo demonstração.").ConfigureAwait(false);
                return 1;
            }

            await host.Services.GetRequiredService<DatabaseInitializer>().InitializeExistingAsync(cancellationToken).ConfigureAwait(false);
            return await ApplyAsync(host.Services.GetRequiredService<IPayeeRuleEditor>(), request, payee, output, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is MystatsConfigurationException or DataKeyException)
        {
            await output.WriteLineAsync(ex.Message).ConfigureAwait(false);
            return 1;
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            await output.WriteLineAsync("O banco não respondeu.").ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>Applies a request over the rules. What was not asked for stays as it was.</summary>
    public static async Task<int> ApplyAsync(
        IPayeeRuleEditor editor, Request request, string payee, TextWriter output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        if (request.Remove)
        {
            bool removed = await editor.RemoveAsync(payee, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(removed ? "Marcação removida." : "Esse estabelecimento não tinha marcação.").ConfigureAwait(false);
            return removed ? 0 : 1;
        }

        PayeeRuleBook book = await editor.GetAsync(cancellationToken).ConfigureAwait(false);
        string key = Payees.Key(payee);
        PayeeRule? current = book.Rules.FirstOrDefault(r => r.Key == key);
        if (current is null && !book.Payees.Any(p => Payees.Key(p.Name) == key))
        {
            await output.WriteLineAsync("Nenhum gasto recente desse estabelecimento: nada foi gravado. Confira o nome.").ConfigureAwait(false);
            return 1;
        }

        bool? subscription = request.Subscription ?? current?.Subscription;
        var rule = new PayeeRule(
            payee, request.Category ?? current?.Category, request.Annual || current?.Annual == true, subscription, subscription == false ? null : request.Name ?? current?.Name);
        await editor.SaveAsync(rule, cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(
            $"Marcação gravada: categoria {(rule.Category is null ? "do banco" : FinanceCategories.Label(rule.Category))}, cobrança anual {(rule.Annual ? "sim" : "não")}, assinatura {(rule.Subscription switch { true => "sim", false => "não", null => "o Mystats decide" })}.").ConfigureAwait(false);
        return 0;
    }
}
