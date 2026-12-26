using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Features;

/// <summary>Explicit invitations, separate from account registration and existing membership administration.</summary>
public sealed class OrganizationInvitations(ICurrentUser currentUser, IOrganizationInvitationRepository repository)
{
    private const int TokenBytes = 32;
    private const string TokenPurpose = "organization-invitation:v1:";

    public Task<Result<List<OrganizationInvitationDto>>> ListAsync(long organizationId, CancellationToken token) =>
        WithActor(organizationId, (org, actor) => repository.ListInvitationsAsync(org, actor, token));

    public Task<Result<OrganizationInvitationIssuedDto>> IssueAsync(IssueOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, async (org, actor) =>
        {
            var request = command.Request;
            if (request.TargetUserId <= 0 || request.TargetUserId == actor
                || request.RoleIds is not { Count: <= 32 } ids
                || ids.Any(id => !TryParseId(id, out _))
                || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
                return Result<OrganizationInvitationIssuedDto>.Failure(OrganizationErrors.InvalidInvitation());

            var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenBytes));
            var receipt = await repository.IssueInvitationAsync(org, actor, request.TargetUserId, ids, Hash(secret), token);
            // The unrecoverable secret is disclosed once, only after SQL commits the hashed invitation.
            return receipt.Match(
                value => Result<OrganizationInvitationIssuedDto>.Success(
                    new(value.InvitationId, org.ToString(CultureInfo.InvariantCulture), secret, value.ExpiresAtUtc)),
                error => Result<OrganizationInvitationIssuedDto>.Failure(error));
        });

    public Task<Result<OrganizationContextDto>> AcceptAsync(AcceptOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
        {
            if (command.Request.Token is not { Length: TokenBytes * 2 } secret
                || !secret.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
                return Task.FromResult(Result<OrganizationContextDto>.Failure(OrganizationErrors.InvalidInvitation()));

            // No current membership is required: SQL consumes only a live invitation bound to this signed active actor.
            return repository.AcceptInvitationAsync(org, actor, Hash(secret), token);
        });

    public Task<Result<bool>> RevokeAsync(RevokeOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
            TryParseId(command.InvitationId, out var id)
                ? repository.RevokeInvitationAsync(org, actor, id, token)
                : Task.FromResult(Result<bool>.Failure(OrganizationErrors.InvalidInvitation())));

    private Task<Result<T>> WithActor<T>(long organizationId, Func<long, int, Task<Result<T>>> operation)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Task.FromResult(Result<T>.Failure(CommonErrors.AuthRequired()));
        if (organizationId <= 0)
            return Task.FromResult(Result<T>.Failure(OrganizationErrors.ScopeRequired()));
        return operation(organizationId, userId);
    }

    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(TokenPurpose + secret));

    private static bool TryParseId(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);
}
