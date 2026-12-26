using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Features;

/// <summary>Obtains the authenticated actor; SQL verifies current membership and permission atomically with resource access.</summary>
public sealed class LabRequestService(ICurrentUser currentUser, ILabRequestRepository repository)
{
    public Task<Result<LabRequestPage>> ListAsync(ListLabRequestsQuery query, CancellationToken token) =>
        WithActor(query.OrganizationId, user => query.Page is >= 1 and <= LabRequestRules.MaximumPage
            && query.PageSize is >= 1 and <= LabRequestRules.MaximumPageSize
            ? repository.ListAsync(user, query.OrganizationId, query.Page, query.PageSize, token)
            : Invalid<LabRequestPage>());

    public Task<Result<LabRequestDto>> GetAsync(GetLabRequestQuery query, CancellationToken token) =>
        WithActor(query.OrganizationId, user => query.RequestId > 0
            ? repository.GetAsync(user, query.OrganizationId, query.RequestId, token)
            : Invalid<LabRequestDto>());

    public Task<Result<LabRequestHistoryPage>> GetHistoryAsync(GetLabRequestHistoryQuery query, CancellationToken token) =>
        WithActor(query.OrganizationId, user => query.RequestId > 0 && query.Page is >= 1 and <= LabRequestRules.MaximumPage
            && query.PageSize is >= 1 and <= LabRequestRules.MaximumHistoryPageSize
            ? repository.GetHistoryAsync(user, query.OrganizationId, query.RequestId, query.Page, query.PageSize, token)
            : Invalid<LabRequestHistoryPage>());

    public Task<Result<LabRequestDto>> CreateAsync(CreateLabRequestCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, user => LabRequestRules.IsContent(command.Body) && command.Body.Version is null
            ? SaveValidatedAsync(user, command.OrganizationId, null, null, command.Body, token)
            : Invalid<LabRequestDto>());

    public Task<Result<LabRequestDto>> UpdateAsync(UpdateLabRequestCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, user => command.RequestId > 0 && LabRequestRules.IsContent(command.Body)
            && LabRequestRules.IsVersion(command.Body.Version)
            ? SaveValidatedAsync(user, command.OrganizationId, command.RequestId, Convert.FromHexString(command.Body.Version!), command.Body, token)
            : Invalid<LabRequestDto>());

    public Task<Result<LabCustomFieldSchemaDto>> GetCustomFieldsAsync(GetLabCustomFieldSchemaQuery query, CancellationToken token) =>
        WithActor(query.OrganizationId, user => repository.GetCustomFieldsAsync(user, query.OrganizationId, query.IncludeInactive, token));

    public Task<Result<MutationLabCustomFieldDto>> CreateCustomFieldAsync(CreateLabCustomFieldCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, user => LabCustomFieldRules.IsSchemaBody(command.Body, creating: true)
            ? repository.SaveCustomFieldAsync(user, command.OrganizationId, null, Convert.FromHexString(command.Body.SchemaVersion!), command.Body, token)
            : InvalidCustom<MutationLabCustomFieldDto>());

    public Task<Result<MutationLabCustomFieldDto>> UpdateCustomFieldAsync(UpdateLabCustomFieldCommand command, CancellationToken token) =>
        WithActor(command.OrganizationId, user => command.FieldId > 0 && LabCustomFieldRules.IsSchemaBody(command.Body, creating: false)
            ? repository.SaveCustomFieldAsync(user, command.OrganizationId, command.FieldId, Convert.FromHexString(command.Body.SchemaVersion!), command.Body, token)
            : InvalidCustom<MutationLabCustomFieldDto>());

    private Task<Result<LabRequestDto>> SaveValidatedAsync(int user, long organizationId, long? requestId, byte[]? expectedVersion,
        SaveLabRequestBody body, CancellationToken token) => LabCustomFieldRules.IsValuesBody(body.CustomFields)
        ? repository.SaveAsync(user, organizationId, requestId, expectedVersion, body, token)
        : InvalidCustom<LabRequestDto>();

    private static Task<Result<T>> InvalidCustom<T>() => Task.FromResult(Result<T>.Failure(LabCustomFieldErrors.Invalid()));

    private Task<Result<T>> WithActor<T>(long organizationId, Func<int, Task<Result<T>>> execute)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Task.FromResult(Result<T>.Failure(CommonErrors.AuthRequired()));
        if (organizationId <= 0)
            return Task.FromResult(Result<T>.Failure(LabRequestErrors.ScopeRequired()));
        return execute(userId);
    }

    private static Task<Result<T>> Invalid<T>() => Task.FromResult(Result<T>.Failure(LabRequestErrors.Invalid()));
}
