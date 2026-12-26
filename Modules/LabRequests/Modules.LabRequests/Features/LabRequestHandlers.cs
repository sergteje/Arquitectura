using BuildingBlocks.Abstractions.Mediator;
using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Features;

public sealed class ListLabRequestsHandler(LabRequestService service) : IRequestHandler<ListLabRequestsQuery, LabRequestPage>
{
    public async ValueTask<Result<LabRequestPage, RequestError>> Handle(ListLabRequestsQuery request, CancellationToken cancellationToken) =>
        (await service.ListAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class GetLabRequestHandler(LabRequestService service) : IRequestHandler<GetLabRequestQuery, LabRequestDto>
{
    public async ValueTask<Result<LabRequestDto, RequestError>> Handle(GetLabRequestQuery request, CancellationToken cancellationToken) =>
        (await service.GetAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class GetLabRequestHistoryHandler(LabRequestService service) : IRequestHandler<GetLabRequestHistoryQuery, LabRequestHistoryPage>
{
    public async ValueTask<Result<LabRequestHistoryPage, RequestError>> Handle(GetLabRequestHistoryQuery request, CancellationToken cancellationToken) =>
        (await service.GetHistoryAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class CreateLabRequestHandler(LabRequestService service) : IRequestHandler<CreateLabRequestCommand, LabRequestDto>
{
    public async ValueTask<Result<LabRequestDto, RequestError>> Handle(CreateLabRequestCommand request, CancellationToken cancellationToken) =>
        (await service.CreateAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class UpdateLabRequestHandler(LabRequestService service) : IRequestHandler<UpdateLabRequestCommand, LabRequestDto>
{
    public async ValueTask<Result<LabRequestDto, RequestError>> Handle(UpdateLabRequestCommand request, CancellationToken cancellationToken) =>
        (await service.UpdateAsync(request, cancellationToken)).ToRequestResult();
}
