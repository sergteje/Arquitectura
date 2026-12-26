using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Documents.Contracts;
using Modules.Documents.Errors;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Features;

public sealed class PdfReportJobService(ICurrentUser currentUser, IOrganizationPermissionAccess permissions,
    IPdfReportJobRepository repository) : IPdfReportJobService
{
    public async Task<Result<PdfReportJobDto>> CreateAsync(long organizationId, long requestId, CreatePdfReportBody? body, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var locale = body?.Locale ?? "es-ES";
        return await ValueTask.FromResult(Result.Success()
                .Ensure(() => requestId > 0 && locale is ("es-ES" or "en-US"), () => PdfReportJobErrors.Invalid()))
            .BindAsync(async _ => await AuthorizeAsync(organizationId, OrganizationPermissionCodes.WriteDocuments, token))
            .BindAsync(async (owner, _) => await repository.CreateAsync(organizationId, owner, requestId, Guid.NewGuid(), locale, token));
    }

    public async Task<Result<PdfReportJobDto>> StatusAsync(long organizationId, Guid id, CancellationToken token) =>
        await (await AuthorizeAsync(organizationId, OrganizationPermissionCodes.ReadDocuments, token))
            .Match(owner => repository.FindAsync(organizationId, owner, id, token),
                error => Task.FromResult(Result<PdfReportJobDto>.Failure(error)));

    public async Task<Result> CancelAsync(long organizationId, Guid id, CancellationToken token) =>
        await (await AuthorizeAsync(organizationId, OrganizationPermissionCodes.WriteDocuments, token))
            .Match(owner => repository.CancelAsync(organizationId, owner, id, token),
                error => Task.FromResult(Result.Failure(error)));

    private async Task<Result<int>> AuthorizeAsync(long organizationId, string documentPermission, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Result<int>.Failure(CommonErrors.AuthRequired());

        // Reports require broad request access: an own-only grant is insufficient.
        var granted = await permissions.RequireAsync(organizationId, OrganizationPermissionCodes.ReadRequests, token)
            .BindAsync(async (_, _) => await permissions.RequireAsync(organizationId, documentPermission, token));
        return granted.Map(_ => userId);
    }
}
