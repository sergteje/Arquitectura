using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Infrastructure.Persistence;

public sealed class DocumentRepository(IDbConnectionFactory connectionFactory, IPrivateDocumentFileStore files, ILogger<DocumentRepository> logger)
    : IDocumentRepository
{
    public Task<Result<DocumentReservation>> ReserveAsync(long organizationId, int ownerId, Guid id, string fileName, string contentType, CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync(async (connection, ct) => (DocumentReservation)await connection.QuerySingleAsync<int>(Command(
            "dbo.sp_Document_Reserve", new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, Id = id, FileName = fileName, ContentType = contentType }, ct)), token));

    public Task<Result<DocumentRecord>> CompleteAsync(long organizationId, int ownerId, Guid id, StoredDocumentFile file, CancellationToken token) =>
        WithScopeAsync(scope => ReadAsync("dbo.sp_Document_Complete", new { StorageScope = scope, OrganizationId = organizationId,
            OwnerUserId = ownerId, Id = id, SizeBytes = file.Length, file.Sha256 }, token));

    public Task<Result<DocumentRecord>> FindAsync(long organizationId, int ownerId, Guid id, CancellationToken token) =>
        WithScopeAsync(scope => ReadAsync("dbo.sp_Document_Find", new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, Id = id }, token));

    public Task<Result<bool>> MarkDeletedAsync(long organizationId, int ownerId, Guid id, CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync((connection, ct) => connection.QuerySingleAsync<bool>(Command("dbo.sp_Document_MarkDeleted",
            new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, Id = id }, ct)), token));

    public Task<Result<List<Guid>>> ClaimCleanupAsync(CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync(async (connection, ct) => (await connection.QueryAsync<Guid>(Command(
            "dbo.sp_Document_ClaimCleanup", new { StorageScope = scope }, ct))).ToList(), token));

    public Task<Result<bool>> ForgetAsync(Guid id, CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync((connection, ct) => connection.QuerySingleAsync<bool>(Command("dbo.sp_Document_Forget",
            new { StorageScope = scope, Id = id }, ct)), token));

    public Task<Result<bool>> ExistsAsync(Guid id, CancellationToken token) =>
        ExecuteAsync((connection, ct) => connection.QuerySingleAsync<bool>(Command("dbo.sp_Document_Exists", new { Id = id }, ct)), token);

    private Task<Result<T>> WithScopeAsync<T>(Func<Guid, Task<Result<T>>> operation) =>
        files.ScopeId.Match(operation, error => Task.FromResult(Result<T>.Failure(error)));

    private async Task<Result<DocumentRecord>> ReadAsync(string procedure, object parameters, CancellationToken token)
    {
        var rows = await ExecuteAsync(async (connection, ct) =>
            (await connection.QueryAsync<DocumentRecord>(Command(procedure, parameters, ct))).ToList(), token);
        return rows.Bind(records => records.Count == 1
            ? Result<DocumentRecord>.Success(records[0])
            : Result<DocumentRecord>.Failure(DocumentFileErrors.NotAvailable()));
    }

    private Task<Result<T>> ExecuteAsync<T>(Func<DbConnection, CancellationToken, Task<T>> operation, CancellationToken token) =>
        Result.TryAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            return await operation(connection, ct);
        }, ClassifyFailure, token);

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A document database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private static CommandDefinition Command(string procedure, object? parameters, CancellationToken token) =>
        new(procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: token);
}
