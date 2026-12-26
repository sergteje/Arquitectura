using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Modules.Documents.Contracts;
using Modules.Documents.Features;
using Modules.Documents.Infrastructure.Jobs;
using Modules.Documents.Infrastructure.Persistence;
using Modules.Documents.Persistence;

namespace Modules.Documents.Infrastructure.DependencyInjection;

public static class DocumentsModuleExtensions
{
    public static IServiceCollection AddDocumentsModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PrivateDocumentStorageOptions>().Configure(options => options.RootDirectory = configuration["Documents:Storage:RootDirectory"]);
        services.AddSingleton<IPrivateDocumentFileStore, PrivateDocumentFileStore>();
        services.AddScoped<IDocumentRepository, DocumentRepository>();
        services.AddScoped<IDocumentService, DocumentService>();
        services.AddScoped<IAuthorizedDocumentReader>(provider => provider.GetRequiredService<IDocumentService>());
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))
            services.AddHostedService<DocumentRecoveryService>();
        return services;
    }
}
