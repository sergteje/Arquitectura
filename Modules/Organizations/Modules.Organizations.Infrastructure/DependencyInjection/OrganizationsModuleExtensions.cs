using BuildingBlocks.Abstractions.Identity;
using Microsoft.Extensions.DependencyInjection;
using Modules.Organizations.Features;
using Modules.Organizations.Infrastructure.Persistence;
using Modules.Organizations.Persistence;

namespace Modules.Organizations.Infrastructure.DependencyInjection;

public static partial class OrganizationsModuleExtensions
{
    public static IServiceCollection AddOrganizationsModule(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<OrganizationAccess>();
        services.AddScoped<IOrganizationAccess>(provider => provider.GetRequiredService<OrganizationAccess>());
        services.AddScoped<OrganizationRbacRepository>();
        services.AddScoped<IOrganizationRbacRepository>(provider => provider.GetRequiredService<OrganizationRbacRepository>());
        services.AddScoped<IOrganizationInvitationRepository>(provider => provider.GetRequiredService<OrganizationRbacRepository>());
        services.AddScoped<OrganizationInvitations>();
        services.AddScoped<OrganizationRbac>();
        services.AddScoped<IOrganizationSettingsRepository, OrganizationSettingsRepository>();
        services.AddScoped<OrganizationSettingsService>();
        services.AddScoped<IOrganizationPermissionAccess>(provider => provider.GetRequiredService<OrganizationRbac>());
        services.AddScoped<IWorkContextRepository, WorkContextRepository>();
        services.AddScoped<WorkContext>();
        services.AddScoped<IDocumentSeriesRepository, DocumentSeriesRepository>();
        services.AddScoped<DocumentSeriesService>();
        return services;
    }
}
