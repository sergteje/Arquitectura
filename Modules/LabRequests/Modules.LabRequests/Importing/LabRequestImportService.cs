using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Contracts;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Importing;

/// <summary>Uses the signed actor, pre-authorizes parsing, and delegates final checks and atomic persistence to SQL.</summary>
public sealed class LabRequestImportService(ICurrentUser currentUser, IOrganizationPermissionAccess permissions,
    ILabRequestImportReader reader, ILabRequestImportRepository repository,LabRequestImportAvailability availability)
{
    public Task<Result<LabRequestImportPreview>> PreviewAsync(PreviewLabRequestImportCommand command, CancellationToken token) =>
        Actor(command.OrganizationId, command.DocumentId)
            .Ensure(_ => availability.Enabled, () => LabRequestImportErrors.NotAvailable())
            .Match(actor => PreviewAuthorizedAsync(actor, command, token),
                error => Task.FromResult(Result<LabRequestImportPreview>.Failure(error)));

    private async Task<Result<LabRequestImportPreview>> PreviewAuthorizedAsync(int actor,
        PreviewLabRequestImportCommand command, CancellationToken token)
    {
        // SQL rechecks current grants atomically. Pass the caller token to each operation;
        // do not add cancellation ahead of a failure already returned by an earlier operation.
        var snapshot = await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.ReadRequests, token)
            .BindAsync(async (_, _) => await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.WriteRequests, token))
            .BindAsync(async (_, _) => await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.ReadRequestNotes, token))
            .BindAsync(async (_, _) => (await repository.CheckEnabledAsync(actor, command.OrganizationId, token))
                .Ensure(enabled => enabled, () => LabRequestImportErrors.Disabled()))
            .BindAsync(async (_, _) => await reader.ReadAsync(command.OrganizationId, command.DocumentId, token));

        return await snapshot.Ensure(parsed => parsed is not null, () => LabRequestImportErrors.InvalidSnapshot())
            .Match(parsed =>
            {
                token.ThrowIfCancellationRequested();
                return repository.StorePreviewAsync(actor, command.OrganizationId, command.DocumentId, parsed, token);
            }, error => Task.FromResult(Result<LabRequestImportPreview>.Failure(error)));
    }

    public Task<Result<LabRequestImportReceipt>> CommitAsync(CommitLabRequestImportCommand command, CancellationToken token) =>
        Actor(command.OrganizationId, command.PreviewId)
            .Ensure(_ => availability.Enabled, () => LabRequestImportErrors.NotAvailable())
            .Match(actor => repository.CommitAsync(actor, command.OrganizationId, command.PreviewId, token),
                error => Task.FromResult(Result<LabRequestImportReceipt>.Failure(error)));

    private Result<int> Actor(long organizationId, Guid id) =>
        (currentUser.IsAuthenticated && currentUser.UserId is { } userId && userId > 0
            ? Result<int>.Success(userId) : Result<int>.Failure(CommonErrors.AuthRequired()))
        .Ensure(_ => organizationId > 0, () => LabRequestErrors.ScopeRequired())
        .Ensure(_ => id != Guid.Empty, () => LabRequestErrors.Invalid());
}
