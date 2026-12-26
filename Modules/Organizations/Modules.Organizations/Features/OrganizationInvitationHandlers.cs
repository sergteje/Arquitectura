using BuildingBlocks.Abstractions.Mediator;
using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class ListOrganizationInvitationsHandler(OrganizationInvitations invitations)
    : IRequestHandler<ListOrganizationInvitationsQuery, List<OrganizationInvitationDto>>
{
    public async ValueTask<Result<List<OrganizationInvitationDto>, RequestError>> Handle(
        ListOrganizationInvitationsQuery request, CancellationToken cancellationToken) =>
        (await invitations.ListAsync(request.OrganizationId, cancellationToken)).ToRequestResult();
}

public sealed class IssueOrganizationInvitationHandler(OrganizationInvitations invitations)
    : IRequestHandler<IssueOrganizationInvitationCommand, OrganizationInvitationIssuedDto>
{
    public async ValueTask<Result<OrganizationInvitationIssuedDto, RequestError>> Handle(
        IssueOrganizationInvitationCommand request, CancellationToken cancellationToken) =>
        (await invitations.IssueAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class AcceptOrganizationInvitationHandler(OrganizationInvitations invitations)
    : IRequestHandler<AcceptOrganizationInvitationCommand, OrganizationContextDto>
{
    public async ValueTask<Result<OrganizationContextDto, RequestError>> Handle(
        AcceptOrganizationInvitationCommand request, CancellationToken cancellationToken) =>
        (await invitations.AcceptAsync(request, cancellationToken)).ToRequestResult();
}

public sealed class RevokeOrganizationInvitationHandler(OrganizationInvitations invitations)
    : IRequestHandler<RevokeOrganizationInvitationCommand, bool>
{
    public async ValueTask<Result<bool, RequestError>> Handle(
        RevokeOrganizationInvitationCommand request, CancellationToken cancellationToken) =>
        (await invitations.RevokeAsync(request, cancellationToken)).ToRequestResult();
}
