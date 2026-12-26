using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Features;

public sealed class OrganizationJobPanel(ICurrentUser currentUser, IOrganizationRbacRepository permissions,
    IOrganizationJobPanelRepository repository) : IOrganizationJobPanel
{
    public async Task<Result<OrganizationJobPage>> ListAsync(long organizationId, int page, int pageSize, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (page is < 1 or > 1_000_000 || pageSize is < 1 or > 100)
            return Result<OrganizationJobPage>.Failure(OrganizationJobErrors.Invalid());

        return await (await AuthorizeAsync(organizationId, token, OrganizationPermissionCodes.ReadJobs))
            .Match(owner => repository.ListAsync(organizationId, owner, page, pageSize, token),
                error => Task.FromResult(Result<OrganizationJobPage>.Failure(error)));
    }

    public async Task<Result> CancelPdfAsync(long organizationId, Guid id, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (id == Guid.Empty)
            return Result.Failure(OrganizationJobErrors.Invalid());

        // The panel has no general scheduler privileges. Cancellation is a feature operation,
        // with both current panel grants and underlying PDF grants rechecked atomically in SQL.
        return await (await AuthorizeAsync(organizationId, token, OrganizationPermissionCodes.ReadJobs,
            OrganizationPermissionCodes.ManageJobs, OrganizationPermissionCodes.ReadRequests,
            OrganizationPermissionCodes.ReadDocuments, OrganizationPermissionCodes.WriteDocuments))
            .Match(owner => repository.CancelPdfAsync(organizationId, owner, id, token),
                error => Task.FromResult(Result.Failure(error)));
    }

    private async Task<Result<int>> AuthorizeAsync(long organizationId, CancellationToken token, params string[] required)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } owner || owner <= 0)
            return Result<int>.Failure(CommonErrors.AuthRequired());
        if (organizationId <= 0)
            return Result<int>.Failure(OrganizationErrors.ScopeRequired());
        // A single current grant read for the preflight; SQL still rechecks atomically.
        var grants = await permissions.PermissionsAsync(organizationId, owner, token);
        return grants.Match(codes => codes is not null && required.All(permission => codes.Any(code => code.Code == permission))
            ? Result<int>.Success(owner) : Result<int>.Failure(OrganizationErrors.Forbidden()), Result<int>.Failure);
    }
}
