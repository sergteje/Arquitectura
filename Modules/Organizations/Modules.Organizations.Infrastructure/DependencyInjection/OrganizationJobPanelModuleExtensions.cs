using Microsoft.Extensions.DependencyInjection;
using Modules.Organizations.Contracts;
using Modules.Organizations.Features;
using Modules.Organizations.Infrastructure.Persistence;
using Modules.Organizations.Persistence;

namespace Modules.Organizations.Infrastructure.DependencyInjection;

public static partial class OrganizationsModuleExtensions
{
    public static IServiceCollection AddOrganizationJobPanel(this IServiceCollection services, bool includeReports)
    {
        services.AddSingleton(new OrganizationJobPanelOptions(includeReports));
        services.AddScoped<IOrganizationJobPanelRepository, OrganizationJobPanelRepository>();
        services.AddScoped<IOrganizationJobPanel, OrganizationJobPanel>();
        return services;
    }
}
