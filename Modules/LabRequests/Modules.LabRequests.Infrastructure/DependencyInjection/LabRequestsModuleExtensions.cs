using BuildingBlocks.Abstractions.Requests;
using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using Modules.LabRequests.Infrastructure.Persistence;
using Modules.LabRequests.Persistence;

namespace Modules.LabRequests.Infrastructure.DependencyInjection;

public static class LabRequestsModuleExtensions
{
    public static IServiceCollection AddLabRequestsModule(this IServiceCollection services)
    {
        services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(new ListLabRequestsValidator())
            .AddContractRequestValidation<GetLabRequestQuery, LabRequestDto>(new GetLabRequestValidator())
            .AddContractRequestValidation<CreateLabRequestCommand, LabRequestDto>(new CreateLabRequestValidator())
            .AddContractRequestValidation<UpdateLabRequestCommand, LabRequestDto>(new UpdateLabRequestValidator())
            .AddContractRequestValidation<SubmitLabRequestCommand, LabRequestSubmissionDto>(new SubmitLabRequestValidator());
        services.AddScoped<ILabRequestRepository, LabRequestRepository>();
        services.AddScoped<IAuthorizedLabRequestReportReader, LabRequestReportReader>();
        services.AddScoped<ILabRequestSubmissionRepository, LabRequestSubmissionRepository>();
        services.AddScoped<LabRequestService>();
        return services;
    }
}
