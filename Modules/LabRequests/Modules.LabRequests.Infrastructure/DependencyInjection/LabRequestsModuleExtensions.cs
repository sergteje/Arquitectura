using BuildingBlocks.Abstractions.Requests;
using BuildingBlocks.Infrastructure.DependencyInjection;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Modules.LabRequests.Infrastructure.Persistence;
using Modules.LabRequests.Infrastructure.Jobs;
using Modules.LabRequests.Persistence;
using Modules.LabRequests.Importing;
using Modules.LabRequests.Infrastructure.Importing;

namespace Modules.LabRequests.Infrastructure.DependencyInjection;

public static class LabRequestsModuleExtensions
{
    public static IServiceCollection AddLabRequestsModule(this IServiceCollection services, IConfiguration configuration,bool importEnabled=false)
    {
        services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(new ListLabRequestsValidator())
            .AddContractRequestValidation<ListLabRequestAuditQuery, LabRequestAuditPage>(new ListLabRequestAuditValidator())
            .AddContractRequestValidation<GetLabRequestQuery, LabRequestDto>(new GetLabRequestValidator())
            .AddContractRequestValidation<GetLabRequestHistoryQuery, LabRequestHistoryPage>(new GetLabRequestHistoryValidator())
            .AddContractRequestValidation<CreateLabRequestCommand, LabRequestDto>(new CreateLabRequestValidator())
            .AddContractRequestValidation<UpdateLabRequestCommand, LabRequestDto>(new UpdateLabRequestValidator())
            .AddContractRequestValidation<SubmitLabRequestCommand, LabRequestSubmissionDto>(new SubmitLabRequestValidator())
            .AddContractRequestValidation<TransitionLabRequestCommand, LabRequestTransitionDto>(new TransitionLabRequestValidator())
            .AddContractRequestValidation<GetLabCustomFieldSchemaQuery, LabCustomFieldSchemaDto>(new GetLabCustomFieldSchemaValidator())
            .AddContractRequestValidation<CreateLabCustomFieldCommand, MutationLabCustomFieldDto>(new CreateLabCustomFieldValidator())
            .AddContractRequestValidation<UpdateLabCustomFieldCommand, MutationLabCustomFieldDto>(new UpdateLabCustomFieldValidator());
        services.AddContractRequestValidation<PreviewLabRequestImportCommand,LabRequestImportPreview>(new PreviewLabRequestImportValidator())
            .AddContractRequestValidation<CommitLabRequestImportCommand,LabRequestImportReceipt>(new CommitLabRequestImportValidator());
        services.AddSingleton(new LabRequestImportAvailability(importEnabled));
        services.AddScoped<ILabRequestImportReader,LabRequestImportReader>();
        services.AddScoped<ILabRequestImportRepository,LabRequestImportRepository>();
        services.AddScoped<LabRequestImportService>();
        services.AddScoped<ILabRequestRepository, LabRequestRepository>();
        services.AddScoped<IAuthorizedLabRequestReportReader, LabRequestReportReader>();
        services.AddScoped<ILabRequestSubmissionRepository, LabRequestSubmissionRepository>();
        services.AddScoped<ILabRequestTransitionRepository, LabRequestTransitionRepository>();
        services.AddScoped<LabRequestService>();
        services.AddContractRequestValidation<GetLabRequestTraceQuery,LabRequestTraceDto>(new GetLabRequestTraceValidator())
            .AddContractRequestValidation<LinkLabRequestCommand,LabRequestTraceDto>(new LinkLabRequestValidator())
            .AddContractRequestValidation<AttachLabRequestCommand,LabRequestTraceDto>(new AttachLabRequestValidator());
        services.AddScoped<ILabRequestTraceRepository,LabRequestTraceRepository>();
        services.AddScoped<LabRequestTraceService>();
        services.AddScoped<ILabRequestOutboxRepository, LabRequestOutboxRepository>();
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton(new LabRequestOutboxConsumerRequirement(LabRequestLocalReceiptConsumer.ConsumerName));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ILabRequestOutboxConsumer, LabRequestLocalReceiptConsumer>());
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"))
            && configuration.GetValue("LabRequests:Outbox:Enabled", true))
            services.AddHostedService<LabRequestOutboxWorker>();
        return services;
    }
}
