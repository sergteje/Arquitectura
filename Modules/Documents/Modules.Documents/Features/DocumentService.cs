using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Identity;
using Modules.Documents.Contracts;
using Modules.Documents.Errors;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Features;

public sealed class DocumentService(ICurrentUser currentUser, IOrganizationPermissionAccess permissions,
    IDocumentRepository repository, IPrivateDocumentFileStore files) : IDocumentService
{
    public async Task<Result<DocumentDto>> UploadAsync(long organizationId, string? fileName, string? contentType, long? declaredLength, Stream input, CancellationToken token)
    {
        if (declaredLength is <= 0 or > DocumentFilePolicy.MaxBytes)
            return Result<DocumentDto>.Failure(DocumentFileErrors.Invalid());

        return await DocumentFilePolicy.ValidateMetadata(fileName, contentType).Match(async validType =>
        {
            var actor = await AuthorizeAsync(organizationId, OrganizationPermissionCodes.WriteDocuments, token);
            return await actor.Match(ownerId => StoreAsync(organizationId, ownerId, fileName!, validType, input, token),
                error => Task.FromResult(Result<DocumentDto>.Failure(error)));
        }, error => Task.FromResult(Result<DocumentDto>.Failure(error)));
    }

    private async Task<Result<DocumentDto>> StoreAsync(long organizationId, int ownerId, string fileName,
        string contentType, Stream input, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var uploadToken = deadline.Token;
        var id = Guid.NewGuid();
        var reserved = await repository.ReserveAsync(organizationId, ownerId, id, fileName, contentType, uploadToken);
        return await reserved.Match(async reservation =>
        {
            if (reservation != DocumentReservation.Reserved)
                return Result<DocumentDto>.Failure(reservation == DocumentReservation.QuotaExceeded
                    ? DocumentErrors.Quota() : DocumentFileErrors.NotAvailable());

            var stored = await files.PublishAsync(id, contentType, input, uploadToken);

            // Recheck the fresh permission/ownership at completion. Never delete an already
            // committed file on an ambiguous DB acknowledgment; recovery handles stale pending rows.
            var completed = await stored.Match(
                file => repository.CompleteAsync(organizationId, ownerId, id, file, uploadToken),
                error => Task.FromResult(Result<DocumentRecord>.Failure(error)));
            return completed.Map(record => record.ToDto());
        }, error => Task.FromResult(Result<DocumentDto>.Failure(error)));
    }

    public async Task<Result<DocumentDto>> StatusAsync(long organizationId, Guid id, CancellationToken token) =>
        (await FindAuthorizedAsync(organizationId, id, token)).Map(record => record.ToDto());

    public async Task<Result<AuthorizedDocumentContent>> OpenAsync(long organizationId, Guid id, CancellationToken token) =>
        await (await FindAuthorizedAsync(organizationId, id, token)).Match(async record =>
        {
            var stream = await files.OpenVerifiedAsync(record.Id, record.SizeBytes, record.Sha256, token);
            return stream.Map(content => new AuthorizedDocumentContent(content, record.FileName, record.ContentType, record.SizeBytes,
                Convert.ToHexString(record.Sha256), record.ExpiresAt));
        }, error => Task.FromResult(Result<AuthorizedDocumentContent>.Failure(error)));

    public async Task<Result<bool>> DeleteAsync(long organizationId, Guid id, CancellationToken token)
    {
        // Logical deletion commits before physical cleanup. The internal recovery loop is
        // responsible for eventual deletion, including when a process dies after this return.
        return await (await AuthorizeAsync(organizationId, OrganizationPermissionCodes.DeleteDocuments, token))
            .Match(async ownerId =>
            {
                var marked = await repository.MarkDeletedAsync(organizationId, ownerId, id, token);
                return marked.Bind(deleted => deleted
                    ? Result<bool>.Success(true)
                    : Result<bool>.Failure(DocumentFileErrors.NotAvailable()));
            }, error => Task.FromResult(Result<bool>.Failure(error)));
    }

    private async Task<Result<DocumentRecord>> FindAuthorizedAsync(long organizationId, Guid id, CancellationToken token) =>
        await (await AuthorizeAsync(organizationId, OrganizationPermissionCodes.ReadDocuments, token))
            .Match(ownerId => repository.FindAsync(organizationId, ownerId, id, token),
                error => Task.FromResult(Result<DocumentRecord>.Failure(error)));

    private async Task<Result<int>> AuthorizeAsync(long organizationId, string permission, CancellationToken token)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not { } userId || userId <= 0)
            return Result<int>.Failure(CommonErrors.AuthRequired());

        return (await permissions.RequireAsync(organizationId, permission, token))
            .Map(_ => userId);
    }
}
