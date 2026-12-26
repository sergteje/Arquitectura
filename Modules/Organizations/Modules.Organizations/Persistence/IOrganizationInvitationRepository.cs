using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public interface IOrganizationInvitationRepository
{
    Task<Result<List<OrganizationInvitationDto>>> ListInvitationsAsync(long organizationId, int actorUserId, CancellationToken token);
    Task<Result<OrganizationInvitationReceiptDto>> IssueInvitationAsync(long organizationId, int actorUserId,
        int targetUserId, List<string?> roleIds, byte[] tokenHash, CancellationToken token);
    Task<Result<OrganizationContextDto>> AcceptInvitationAsync(long organizationId, int actorUserId, byte[] tokenHash,
        CancellationToken token);
    Task<Result<bool>> RevokeInvitationAsync(long organizationId, int actorUserId, long invitationId, CancellationToken token);
}
