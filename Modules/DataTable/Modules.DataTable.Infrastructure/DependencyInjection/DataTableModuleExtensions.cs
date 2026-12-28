using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Modules.DataTable.Infrastructure.Persistence.Scoped;

namespace Modules.DataTable.Infrastructure.DependencyInjection;

/// <summary>
/// Composition root for the DataTable module.
/// </summary>
public static class DataTableModuleExtensions
{
    /// <summary>
    /// Registers the DataTable module: handlers, validators and persistence.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddDataTableModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services
            .AddContractRequestValidation<GetDataTableGridDataQuery, PaginatedResponse<Dictionary<string, object>>>(
                new GetDataTableGridDataQueryValidator())
            .AddContractRequestValidation<CreateDataTableExportCommand, DataTableExportResponseDto>(
                new CreateDataTableExportCommandValidator())
            .AddContractRequestValidation<GetDataTableDefinitionQuery, DataTableDefinitionDto>(
                new GetDataTableDefinitionQueryValidator())
            .AddContractRequestValidation<GetDataTablePreferencesQuery, DataTablePreferencesResponseDto>(
                new GetDataTablePreferencesQueryValidator())
            .AddContractRequestValidation<DeleteDataTablePreferencesCommand, Unit>(
                new DeleteDataTablePreferencesCommandValidator())
            .AddContractRequestValidation<SaveDataTablePreferencesCommand, DataTablePreferencesResponseDto>(
                new SaveDataTablePreferencesCommandValidator())
            .AddContractRequestValidation<GetDataTableViewsQuery, List<DataTableViewDto>>(
                new GetDataTableViewsQueryValidator())
            .AddContractRequestValidation<GetDataTableViewQuery, DataTableViewDto>(
                new GetDataTableViewQueryValidator())
            .AddContractRequestValidation<CreateDataTableViewCommand, DataTableViewDto>(
                new CreateDataTableViewCommandValidator())
            .AddContractRequestValidation<UpdateDataTableViewCommand, DataTableViewDto>(
                new UpdateDataTableViewCommandValidator())
            .AddContractRequestValidation<DeleteDataTableViewCommand, Unit>(
                new DeleteDataTableViewCommandValidator())
            .AddContractRequestValidation<GetDataTableExportStatusQuery, DataTableExportStatusDto>(
                new GetDataTableExportStatusQueryValidator())
            .AddContractRequestValidation<GetDataTableExportDownloadQuery, DataTableExportDownload>(
                new GetDataTableExportDownloadQueryValidator())
            .AddContractRequestValidation<SetDefaultDataTableViewCommand, DataTableViewDto>(
                new SetDefaultDataTableViewCommandValidator());

        services.AddOptions<DataTableExportOptions>()
            .Bind(configuration.GetSection(DataTableExportOptions.SectionName));

        services.AddScoped<IGridDataProvider, WeatherForecastGridDataProvider>();
        services.AddScoped<IGridDataProviderRegistry, GridDataProviderRegistry>();
        services.AddScoped<IDataTableRepository, DataTableRepository>();
        services.AddScoped<ILabRequestGridRepository, LabRequestGridRepository>();
        services.AddScoped<ILabRequestGridProvider, LabRequestGridDataProvider>();
        services.AddScoped<LabRequestGridService>();
        services.AddScoped<ExportFileStorage>();
        services.AddScoped<IExportFileStorage>(provider => provider.GetRequiredService<ExportFileStorage>());
        services.AddScoped<IExportJobQueue, BackgroundJobExportJobQueue>();
        services.AddScoped<DataTableExportJob>();
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
            services.AddHostedService<ExportRecoveryService>();

        return services;
    }
}
