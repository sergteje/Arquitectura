using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.Documents.Contracts;
using Modules.Documents.Features;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Infrastructure.Persistence;
using Modules.Documents.Persistence;
using QuestPDF.Infrastructure;

namespace Modules.Documents.Infrastructure.DependencyInjection;

public static class DocumentsModuleExtensions
{
    public static IServiceCollection AddDocumentsModule(this IServiceCollection services, IConfiguration configuration, bool reportsEnabled = false)
    {
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddOptions<PrivateDocumentStorageOptions>().Configure(options => options.RootDirectory = configuration["Documents:Storage:RootDirectory"]);
        services.AddSingleton<IPrivateDocumentFileStore, PrivateDocumentFileStore>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IDocumentTraceScope, DocumentTraceScope>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IAuthorizedDocumentReader>(provider => provider.GetRequiredService<IDocumentService>());
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
            services.AddHostedService<DocumentRecoveryService>();
        if (reportsEnabled)
        {
            // Explicit lab-only startup selection; the renderer never changes the license.
            QuestPDF.Settings.License = LicenseType.Community;
            services.AddScoped<IPdfReportJobScope, PdfReportJobScope>();
            services.AddScoped<IPdfReportJobRepository, PdfReportJobRepository>();
            services.AddScoped<IPdfReportJobService, PdfReportJobService>();
            services.AddScoped<PdfReportJob>();
            if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
                services.AddHostedService<PdfReportDispatchService>();
        }
        return services;
    }
}
