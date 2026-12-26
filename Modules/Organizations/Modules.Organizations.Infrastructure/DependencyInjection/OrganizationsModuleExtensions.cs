using BuildingBlocks.Abstractions.Identity;
using Microsoft.Extensions.DependencyInjection;
using Modules.Organizations.Features;
using Modules.Organizations.Infrastructure.Persistence;
using Modules.Organizations.Persistence;

namespace Modules.Organizations.Infrastructure.DependencyInjection;

public static class OrganizationsModuleExtensions
{
    public static IServiceCollection AddOrganizationsModule(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<OrganizationAccess>();
        services.AddScoped<IOrganizationAccess>(provider => provider.GetRequiredService<OrganizationAccess>());
        return services;
    }
}
