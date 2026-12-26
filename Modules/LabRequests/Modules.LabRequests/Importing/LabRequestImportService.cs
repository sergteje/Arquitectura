using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Importing;

/// <summary>Uses the signed actor, pre-authorizes parsing, and delegates final checks and atomic persistence to SQL.</summary>
public sealed class LabRequestImportService(ICurrentUser currentUser, IOrganizationPermissionAccess permissions,
    ILabRequestImportReader reader, ILabRequestImportRepository repository,LabRequestImportAvailability availability)
{
    public async Task<Result<LabRequestImportPreview>> PreviewAsync(PreviewLabRequestImportCommand command, CancellationToken token)
    {
        if (!Actor(command.OrganizationId, command.DocumentId).TryGetValue(out var actor, out var error))
            return Result<LabRequestImportPreview>.Failure(error);
        if (!availability.Enabled) return Result<LabRequestImportPreview>.Failure(LabRequestImportErrors.NotAvailable());

        // These preflight checks protect parsing time. SQL rechecks current grants atomically.
        var read = await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.ReadRequests, token);
        if (read.TryGetError(out error)) return Result<LabRequestImportPreview>.Failure(error);
        var write = await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.WriteRequests, token);
        if (write.TryGetError(out error)) return Result<LabRequestImportPreview>.Failure(error);
        var notes = await permissions.RequireAsync(command.OrganizationId, OrganizationPermissionCodes.ReadRequestNotes, token);
        if (notes.TryGetError(out error)) return Result<LabRequestImportPreview>.Failure(error);

        var snapshot = await reader.ReadAsync(command.OrganizationId, command.DocumentId, token);
        if (!snapshot.TryGetValue(out var parsed, out error))
            return Result<LabRequestImportPreview>.Failure(error);

        if (parsed is null)
            return Result<LabRequestImportPreview>.Failure(LabRequestImportErrors.InvalidSnapshot());
        token.ThrowIfCancellationRequested();
        return await repository.StorePreviewAsync(actor, command.OrganizationId, command.DocumentId, parsed, token);
    }

    public Task<Result<LabRequestImportReceipt>> CommitAsync(CommitLabRequestImportCommand command, CancellationToken token) =>
        Actor(command.OrganizationId, command.PreviewId).Match(
            actor => availability.Enabled
                ? repository.CommitAsync(actor, command.OrganizationId, command.PreviewId, token)
                : Task.FromResult(Result<LabRequestImportReceipt>.Failure(LabRequestImportErrors.NotAvailable())),
            error => Task.FromResult(Result<LabRequestImportReceipt>.Failure(error)));

    private Result<int> Actor(long organizationId, Guid id)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Result<int>.Failure(CommonErrors.AuthRequired());
        if (organizationId <= 0)
            return Result<int>.Failure(LabRequestErrors.ScopeRequired());
        if (id == Guid.Empty)
            return Result<int>.Failure(LabRequestErrors.Invalid());
        return Result<int>.Success(userId);
    }
}
