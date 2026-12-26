using System.Globalization;
using BuildingBlocks.Abstractions.Identity;
using BuildingBlocks.Abstractions.Mediator;
using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class ListMyOrganizationsQueryHandler(OrganizationAccess access)
    : IRequestHandler<ListMyOrganizationsQuery, List<OrganizationMembershipDto>>
{
    public async ValueTask<Result<List<OrganizationMembershipDto>, RequestError>> Handle(
        ListMyOrganizationsQuery request, CancellationToken cancellationToken) =>
        (await access.ListAsync(cancellationToken)).ToRequestResult();
}

public sealed class ResolveOrganizationContextQueryHandler(IOrganizationAccess access)
    : IRequestHandler<ResolveOrganizationContextQuery, OrganizationContextDto>
{
    public async ValueTask<Result<OrganizationContextDto, RequestError>> Handle(
        ResolveOrganizationContextQuery request, CancellationToken cancellationToken)
    {
        var scope = await access.ResolveAsync(request.OrganizationId, cancellationToken);
        return scope.Match(
            id => Result<OrganizationContextDto>.Success(new(id.ToString(CultureInfo.InvariantCulture))),
            error => Result<OrganizationContextDto>.Failure(error)).ToRequestResult();
    }
}
