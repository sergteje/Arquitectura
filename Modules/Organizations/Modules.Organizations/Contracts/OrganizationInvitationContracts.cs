using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

public sealed record OrganizationInvitationReceiptDto(string InvitationId, DateTimeOffset ExpiresAtUtc);

public sealed record OrganizationInvitationIssuedDto(string InvitationId, string OrganizationId,
    string Token, DateTimeOffset ExpiresAtUtc)
{
    public override string ToString() => $"Invitation {InvitationId} for organization {OrganizationId} (token redacted)";
}

public sealed record OrganizationInvitationDto(string InvitationId, int TargetUserId, int IssuerUserId,
    DateTimeOffset ExpiresAtUtc, string State, List<OrganizationRoleRefDto> Roles);

public sealed record IssueOrganizationInvitationRequest(int TargetUserId, List<string?>? RoleIds);

public sealed record AcceptOrganizationInvitationRequest(string? Token)
{
    public override string ToString() => "Invitation acceptance (token redacted)";
}

public sealed record ListOrganizationInvitationsQuery(long OrganizationId) : IQuery<List<OrganizationInvitationDto>>;
public sealed record IssueOrganizationInvitationCommand(long OrganizationId, IssueOrganizationInvitationRequest Request)
    : ICommand<OrganizationInvitationIssuedDto>;
public sealed record AcceptOrganizationInvitationCommand(long OrganizationId, AcceptOrganizationInvitationRequest Request)
    : ICommand<OrganizationContextDto>;
public sealed record RevokeOrganizationInvitationCommand(long OrganizationId, string InvitationId) : ICommand<bool>;
