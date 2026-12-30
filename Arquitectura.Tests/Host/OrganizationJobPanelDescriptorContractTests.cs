using Microsoft.Extensions.DependencyInjection;
using Modules.Organizations.Contracts;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Organizations.Persistence;
using Xunit;

namespace Arquitectura.Tests.Host;

public sealed class OrganizationJobPanelDescriptorContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrganizationJobPanelRegistration_PreservesExplicitReportOption(bool includeReports)
    {
        var services = new ServiceCollection();

        Assert.Same(services, services.AddOrganizationJobPanel(includeReports));

        var descriptor = Descriptor<OrganizationJobPanelOptions>(services);
        Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
        Assert.Equal(includeReports, Assert.IsType<OrganizationJobPanelOptions>(descriptor.ImplementationInstance).IncludeReports);
        AssertRegistration<IOrganizationJobPanelRepository>(services, "OrganizationJobPanelRepository", ServiceLifetime.Scoped);
        AssertRegistration<IOrganizationJobPanel>(services, "OrganizationJobPanel", ServiceLifetime.Scoped);
    }

    private static ServiceDescriptor Descriptor<TService>(IServiceCollection services) =>
        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(TService));

    private static void AssertRegistration<TService>(IServiceCollection services, string implementation, ServiceLifetime lifetime)
    {
        var descriptor = Descriptor<TService>(services);
        Assert.Equal(lifetime, descriptor.Lifetime);
        Assert.Equal(implementation, descriptor.ImplementationType?.Name);
    }
}
