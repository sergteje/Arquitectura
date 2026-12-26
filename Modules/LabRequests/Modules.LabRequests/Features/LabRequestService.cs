using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Features;

/// <summary>Obtains the authenticated actor; SQL verifies current membership and permission atomically with resource access.</summary>
public sealed class LabRequestService(ICurrentUser currentUser, ILabRequestRepository repository)
{
    public Task<Result<LabRequestAuditPage>> ListAuditAsync(ListLabRequestAuditQuery query, CancellationToken token) =>
        Actor(query.OrganizationId)
            .Ensure(_ => LabRequestAuditRules.IsValid(query), () => LabRequestErrors.Invalid())
            .Match(user => repository.ListAuditAsync(user, query, token),
                error => Task.FromResult(Result<LabRequestAuditPage>.Failure(error)));

    public Task<Result<LabRequestPage>> ListAsync(ListLabRequestsQuery query, CancellationToken token) =>
        Actor(query.OrganizationId)
            .Ensure(_ => query.Page is >= 1 and <= LabRequestRules.MaximumPage
                && query.PageSize is >= 1 and <= LabRequestRules.MaximumPageSize, () => LabRequestErrors.Invalid())
            .Match(user => repository.ListAsync(user, query.OrganizationId, query.Page, query.PageSize, token),
                error => Task.FromResult(Result<LabRequestPage>.Failure(error)));

    public Task<Result<LabRequestDto>> GetAsync(GetLabRequestQuery query, CancellationToken token) =>
        Actor(query.OrganizationId)
            .Ensure(_ => query.RequestId > 0, () => LabRequestErrors.Invalid())
            .Match(user => repository.GetAsync(user, query.OrganizationId, query.RequestId, token),
                error => Task.FromResult(Result<LabRequestDto>.Failure(error)));

    public Task<Result<LabRequestHistoryPage>> GetHistoryAsync(GetLabRequestHistoryQuery query, CancellationToken token) =>
        Actor(query.OrganizationId)
            .Ensure(_ => query.RequestId > 0 && query.Page is >= 1 and <= LabRequestRules.MaximumPage
                && query.PageSize is >= 1 and <= LabRequestRules.MaximumHistoryPageSize, () => LabRequestErrors.Invalid())
            .Match(user => repository.GetHistoryAsync(user, query.OrganizationId, query.RequestId, query.Page, query.PageSize, token),
                error => Task.FromResult(Result<LabRequestHistoryPage>.Failure(error)));

    public Task<Result<LabRequestDto>> CreateAsync(CreateLabRequestCommand command, CancellationToken token) =>
        Actor(command.OrganizationId)
            .Ensure(_ => LabRequestRules.IsContent(command.Body) && command.Body.Version is null, () => LabRequestErrors.Invalid())
            .Ensure(_ => LabCustomFieldRules.IsValuesBody(command.Body.CustomFields), () => LabCustomFieldErrors.Invalid())
            .Match(user => repository.SaveAsync(user, command.OrganizationId, null, null, command.Body, token),
                error => Task.FromResult(Result<LabRequestDto>.Failure(error)));

    public Task<Result<LabRequestDto>> UpdateAsync(UpdateLabRequestCommand command, CancellationToken token) =>
        Actor(command.OrganizationId)
            .Ensure(_ => command.RequestId > 0 && LabRequestRules.IsContent(command.Body)
                && LabRequestRules.IsVersion(command.Body.Version), () => LabRequestErrors.Invalid())
            .Ensure(_ => LabCustomFieldRules.IsValuesBody(command.Body.CustomFields), () => LabCustomFieldErrors.Invalid())
            .Match(user => repository.SaveAsync(user, command.OrganizationId, command.RequestId,
                    Convert.FromHexString(command.Body.Version!), command.Body, token),
                error => Task.FromResult(Result<LabRequestDto>.Failure(error)));

    public Task<Result<LabCustomFieldSchemaDto>> GetCustomFieldsAsync(GetLabCustomFieldSchemaQuery query, CancellationToken token) =>
        Actor(query.OrganizationId).Match(user => repository.GetCustomFieldsAsync(user, query.OrganizationId, query.IncludeInactive, token),
            error => Task.FromResult(Result<LabCustomFieldSchemaDto>.Failure(error)));

    public Task<Result<MutationLabCustomFieldDto>> CreateCustomFieldAsync(CreateLabCustomFieldCommand command, CancellationToken token) =>
        Actor(command.OrganizationId)
            .Ensure(_ => LabCustomFieldRules.IsSchemaBody(command.Body, creating: true), () => LabCustomFieldErrors.Invalid())
            .Match(user => repository.SaveCustomFieldAsync(user, command.OrganizationId, null,
                    Convert.FromHexString(command.Body.SchemaVersion!), command.Body, token),
                error => Task.FromResult(Result<MutationLabCustomFieldDto>.Failure(error)));

    public Task<Result<MutationLabCustomFieldDto>> UpdateCustomFieldAsync(UpdateLabCustomFieldCommand command, CancellationToken token) =>
        Actor(command.OrganizationId)
            .Ensure(_ => command.FieldId > 0 && LabCustomFieldRules.IsSchemaBody(command.Body, creating: false), () => LabCustomFieldErrors.Invalid())
            .Match(user => repository.SaveCustomFieldAsync(user, command.OrganizationId, command.FieldId,
                    Convert.FromHexString(command.Body.SchemaVersion!), command.Body, token),
                error => Task.FromResult(Result<MutationLabCustomFieldDto>.Failure(error)));

    private Result<int> Actor(long organizationId) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId > 0
            ? Result<int>.Success(userId) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => LabRequestErrors.ScopeRequired());
}
