using Mystats.App;
using Mystats.App.ViewModels;
using Mystats.Core.Collection;
using Mystats.Core.Payments;
using Microsoft.Extensions.DependencyInjection;

namespace Mystats.Tests.App;

public class HostTests
{
    [Fact]
    public void The_app_graph_resolves_without_creating_any_service()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        MystatsHost.ConfigureServices(services, new SyncDispatcher());

        // Validates that every constructor dependency of every registration can be satisfied.
        using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Nothing is resolved: that would read the settings folder and the vault of whoever runs the tests.
        Assert.Contains(services, d => d.ServiceType == typeof(ICollector));
        Assert.Contains(services, d => d.ServiceType == typeof(ShellViewModel));

        // The wallet takes it as optional: without the registration it would go back to simulating, in silence.
        Assert.Contains(services, d => d.ServiceType == typeof(BillPaymentService));
    }
}
