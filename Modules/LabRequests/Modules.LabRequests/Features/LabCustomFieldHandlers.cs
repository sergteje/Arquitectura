using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Features;

public sealed class GetLabCustomFieldSchemaHandler(LabRequestService service)
    : IRequestHandler<GetLabCustomFieldSchemaQuery, LabCustomFieldSchemaDto>
{
    public async ValueTask<Result<LabCustomFieldSchemaDto, RequestError>> Handle(GetLabCustomFieldSchemaQuery request,
        CancellationToken cancellationToken) => (await service.GetCustomFieldsAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class CreateLabCustomFieldHandler(LabRequestService service)
    : IRequestHandler<CreateLabCustomFieldCommand, MutationLabCustomFieldDto>
{
    public async ValueTask<Result<MutationLabCustomFieldDto, RequestError>> Handle(CreateLabCustomFieldCommand request,
        CancellationToken cancellationToken) => (await service.CreateCustomFieldAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class UpdateLabCustomFieldHandler(LabRequestService service)
    : IRequestHandler<UpdateLabCustomFieldCommand, MutationLabCustomFieldDto>
{
    public async ValueTask<Result<MutationLabCustomFieldDto, RequestError>> Handle(UpdateLabCustomFieldCommand request,
        CancellationToken cancellationToken) => (await service.UpdateCustomFieldAsync(request, cancellationToken)).ToRequestResult();
}
