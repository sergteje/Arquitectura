using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Organizations.Features;

/// <summary>Explicit invitations, separate from account registration and existing membership administration.</summary>
public sealed class OrganizationInvitations(ICurrentUser currentUser, IOrganizationInvitationRepository repository)
{
    private const int TokenBytes = 32;
    private const string TokenPurpose = "organization-invitation:v1:";

    public Task<Result<List<OrganizationInvitationDto>>> ListAsync(long organizationId, CancellationToken token) =>
        WithActor(organizationId, (org, actor) => repository.ListInvitationsAsync(org, actor, token));

    public Task<Result<OrganizationInvitationIssuedDto>> IssueAsync(IssueOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
            Result<IssueOrganizationInvitationRequest>.Success(command.Request)
                .Ensure(request => request.TargetUserId > 0 && request.TargetUserId != actor
                    && request.RoleIds is { Count: <= 32 } ids
                    && ids.All(id => TryParseId(id, out _))
                    && ids.Distinct(StringComparer.Ordinal).Count() == ids.Count, () => OrganizationErrors.InvalidInvitation())
                .Match(async request =>
                {
                    var secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(TokenBytes));
                    var receipt = await repository.IssueInvitationAsync(org, actor, request.TargetUserId, request.RoleIds!, Hash(secret), token);
                    // The unrecoverable secret is disclosed once, only after SQL commits the hashed invitation.
                    return receipt.Map(value => new OrganizationInvitationIssuedDto(value.InvitationId,
                        org.ToString(CultureInfo.InvariantCulture), secret, value.ExpiresAtUtc));
                }, error => Task.FromResult(Result<OrganizationInvitationIssuedDto>.Failure(error))));

    public Task<Result<OrganizationContextDto>> AcceptAsync(AcceptOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
            Result<string?>.Success(command.Request.Token)
                .RequireValue(() => OrganizationErrors.InvalidInvitation())
                .Ensure(secret => secret.Length == TokenBytes * 2
                    && secret.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f'), () => OrganizationErrors.InvalidInvitation())
                // No current membership is required: SQL consumes only a live invitation bound to this signed active actor.
                .Match(secret => repository.AcceptInvitationAsync(org, actor, Hash(secret), token),
                    error => Task.FromResult(Result<OrganizationContextDto>.Failure(error))));

    public Task<Result<bool>> RevokeAsync(RevokeOrganizationInvitationCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
            TryParseId(command.InvitationId, out var id)
                ? repository.RevokeInvitationAsync(org, actor, id, token)
                : Task.FromResult(Result<bool>.Failure(OrganizationErrors.InvalidInvitation())));

    private Task<Result<T>> WithActor<T>(long organizationId, Func<long, int, Task<Result<T>>> operation) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId > 0
            ? Result<int>.Success(userId) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => OrganizationErrors.ScopeRequired())
        .Match(actor => operation(organizationId, actor), error => Task.FromResult(Result<T>.Failure(error)));

    private static byte[] Hash(string secret) => SHA256.HashData(Encoding.UTF8.GetBytes(TokenPurpose + secret));

    private static bool TryParseId(string? value, out long id) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);
}
