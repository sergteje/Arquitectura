using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Notifications.Contracts;
using Modules.Notifications.Errors;
using Modules.Notifications.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Notifications.Features;

/// <summary>Reads or marks only a signed user's own, currently visible organization inbox.</summary>
public sealed class OrganizationInbox(ICurrentUser currentUser, IOrganizationNotificationRepository repository)
{
    public Task<Result<OrganizationNotificationPageDto>> ListAsync(ListOrganizationNotificationsQuery query, CancellationToken token) =>
        WithActor(query.OrganizationId, (org, actor) =>
        {
            long? before = null;
            if (query.BeforeId is not null)
            {
                if (!NotificationScopeId.TryParse(query.BeforeId, out var value))
                    return Task.FromResult(Result<OrganizationNotificationPageDto>.Failure(OrganizationNotificationErrors.Invalid()));
                before = value;
            }
            return query.Limit is < 1 or > 100
                ? Task.FromResult(Result<OrganizationNotificationPageDto>.Failure(OrganizationNotificationErrors.Invalid()))
                : repository.ListAsync(org, actor, before, query.Limit, token);
        });

    public Task<Result<bool>> MarkReadAsync(MarkOrganizationNotificationReadCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, (org, actor) =>
            NotificationScopeId.TryParse(command.NotificationId, out var id)
                ? repository.MarkReadAsync(org, actor, id, token)
                : Task.FromResult(Result<bool>.Failure(OrganizationNotificationErrors.Invalid())));

    private Task<Result<T>> WithActor<T>(long organizationId, Func<long, int, Task<Result<T>>> operation) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId > 0
            ? Result<int>.Success(userId) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => OrganizationNotificationErrors.ScopeRequired())
        .Match(actor => operation(organizationId, actor), error => Task.FromResult(Result<T>.Failure(error)));

}
