using BuildingBlocks.Abstractions.Mediator;
using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class GetOrganizationSettingsHandler(OrganizationSettingsService service)
    : IRequestHandler<GetOrganizationSettingsQuery, OrganizationSettingsDto>
{
    public async ValueTask<Result<OrganizationSettingsDto, RequestError>> Handle(GetOrganizationSettingsQuery request,
        CancellationToken cancellationToken) => (await service.ReadAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class SetOrganizationSettingsHandler(OrganizationSettingsService service)
    : IRequestHandler<SetOrganizationSettingsCommand, OrganizationSettingsDto>
{
    public async ValueTask<Result<OrganizationSettingsDto, RequestError>> Handle(SetOrganizationSettingsCommand request,
        CancellationToken cancellationToken) => (await service.WriteAsync(request, cancellationToken)).ToRequestResult();
}
