using Mystats.Core.Collection;
using Mystats.Sources.Sites.Analytics;
using Mystats.Sources.Sites.Sales;
using Mystats.Sources.Sites.Uptime;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Mystats.Sources.Sites;

/// <summary>DI registration of the sites source.</summary>
public static class SitesSourceServiceCollectionExtensions
{
    /// <summary>
    /// Registers the two collectors, <c>sites.uptime</c> (every 5 minutes) and <c>sites.analytics</c> (every hour), as
    /// <see cref="ICollector"/>, with the typed Cloudflare client and the HTTP probe. Requires <c>AddMystatsCore</c> and
    /// <c>AddMystatsData</c>. The HTTP client's built-in request logging is removed: it would write URLs to the log. The
    /// Cloudflare client follows no redirect (<see cref="ApiHttpHandler"/>); the probe follows them, to public addresses only.
    /// </summary>
    public static IServiceCollection AddMystatsSitesSource(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddHttpClient<CloudflareClient>(http =>
            {
                http.BaseAddress = CloudflareClient.BaseAddress;
                http.Timeout = CloudflareClient.RequestTimeout;
            })
            .ConfigurePrimaryHttpMessageHandler(() => ApiHttpHandler.Create())
            .RemoveAllLoggers();

        services.TryAddSingleton<ISiteProbe>(sp => new HttpSiteProbe(sp.GetRequiredService<TimeProvider>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICollector, UptimeCollector>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICollector, AnalyticsCollector>());
        return services;
    }

    /// <summary>
    /// Registers the <c>sites.sales</c> collector (every hour) and the check of a new Stripe key. Only the app calls it: the
    /// keys are in the vault of the owner's PC, so the server worker does not read sales.
    /// </summary>
    public static IServiceCollection AddMystatsSalesSource(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services
            .AddHttpClient<StripeClient>(http =>
            {
                http.BaseAddress = StripeClient.BaseAddress;
                http.Timeout = StripeClient.RequestTimeout;
            })
            .ConfigurePrimaryHttpMessageHandler(() => ApiHttpHandler.Create())
            .RemoveAllLoggers();

        services.TryAddSingleton<ISalesKeyCheck, SalesKeyCheck>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ICollector, SalesCollector>());
        return services;
    }
}
