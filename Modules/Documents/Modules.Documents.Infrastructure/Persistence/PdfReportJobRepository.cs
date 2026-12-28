using BuildingBlocks.Infrastructure.Jobs;
using System.Data;
using System.Data.Common;
using System.Globalization;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Documents.Contracts;
using Modules.Documents.Errors;
using Modules.Documents.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.Documents.Infrastructure.Persistence;

public sealed class PdfReportJobRepository(IDbConnectionFactory connectionFactory, IPrivateDocumentFileStore files,
    ILogger<PdfReportJobRepository> logger) : IPdfReportJobRepository
{
    public Task<Result<PdfReportJobDto>> CreateAsync(long organizationId, int ownerId, long requestId, Guid id, string locale, CancellationToken token) =>
        WithScopeAsync(async scope =>
        {
            var result = await ExecuteAsync((connection, ct) => connection.QuerySingleAsync<CreateResponse>(Command(
                "dbo.sp_PdfReport_Create", new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, RequestId = requestId, Id = id, Locale = locale, TraceParent = DurableJobTrace.CaptureServerTraceParent() }, ct)), token);
            return result.Bind(response => response.Code switch
            {
                0 when response.SourceVersion is { Length: 8 } && response.ExpiresAt is { } expires =>
                    Result<PdfReportJobDto>.Success(new(id, requestId.ToString(CultureInfo.InvariantCulture), Convert.ToHexString(response.SourceVersion),
                        locale, "Pending", null, null, response.CreatedAt, expires)),
                1 => Result<PdfReportJobDto>.Failure(PdfReportJobErrors.NotAvailable()),
                2 => Result<PdfReportJobDto>.Failure(PdfReportJobErrors.Quota()),
                3 => Result<PdfReportJobDto>.Failure(PdfReportJobErrors.Invalid()),
                _ => Result<PdfReportJobDto>.Failure(CommonErrors.DatabaseError())
            });
        });

    public Task<Result<PdfReportJobDto>> FindAsync(long organizationId, int ownerId, Guid id, CancellationToken token) =>
        WithScopeAsync(async scope =>
        {
            var result = await ExecuteAsync(async (connection, ct) => (await connection.QueryAsync<JobRow>(Command(
                "dbo.sp_PdfReport_Find", new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, Id = id }, ct))).ToList(), token);

            return result.Bind(rows => rows.Count == 1 && rows[0].SourceVersion is { Length: 8 }
                ? Result<PdfReportJobDto>.Success(rows[0].ToDto()) : Result<PdfReportJobDto>.Failure(PdfReportJobErrors.NotAvailable()));
        });

    public async Task<Result> CancelAsync(long organizationId, int ownerId, Guid id, CancellationToken token)
    {
        var result = await WithScopeAsync(scope => ExecuteAsync((connection, ct) => connection.QuerySingleAsync<int>(Command(
            "dbo.sp_PdfReport_Cancel", new { StorageScope = scope, OrganizationId = organizationId, OwnerUserId = ownerId, Id = id }, ct)), token));
        return result.Match(code => code switch
        {
            0 => Result.Success(),
            2 => Result.Failure(PdfReportJobErrors.Conflict()),
            _ => Result.Failure(PdfReportJobErrors.NotAvailable())
        }, Result.Failure);
    }

    public Task<Result<List<Guid>>> ClaimDispatchAsync(CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync(async (connection, ct) => (await connection.QueryAsync<Guid>(Command("dbo.sp_PdfReport_Dispatch",
            new { StorageScope = scope }, ct))).ToList(), token));

    public Task<Result<List<PdfReportExecution>>> ClaimAsync(Guid id, Guid executionId, Guid documentId, CancellationToken token) =>
        WithScopeAsync(scope => ExecuteAsync(async (connection, ct) => (await connection.QueryAsync<PdfReportExecution>(Command(
            "dbo.sp_PdfReport_Claim", new { StorageScope = scope, Id = id, ExecutionId = executionId, DocumentId = documentId }, ct))).ToList(), token));

    public async Task<Result> CompleteAsync(Guid id, Guid executionId, Guid documentId, StoredDocumentFile file, CancellationToken token)
    {
        var result = await WithScopeAsync(scope => ExecuteAsync((connection, ct) => connection.QuerySingleAsync<int>(Command(
            "dbo.sp_PdfReport_Complete", new { StorageScope = scope, Id = id, ExecutionId = executionId, DocumentId = documentId,
                SizeBytes = file.Length, file.Sha256 }, ct)), token));
        return result.Ensure(code => code == 0, () => PdfReportJobErrors.NotAvailable()).ToUnitResult();
    }

    public async Task<Result> ResolveFailureAsync(Guid id, Guid executionId, bool retry, string errorCode, CancellationToken token)
    {
        var result = await WithScopeAsync(scope => ExecuteAsync((connection, ct) => connection.QuerySingleAsync<bool>(Command(
            "dbo.sp_PdfReport_ResolveFailure", new { StorageScope = scope, Id = id, ExecutionId = executionId, Retry = retry, ErrorCode = errorCode }, ct)), token));
        return result.Ensure(done => done, () => PdfReportJobErrors.Failed()).ToUnitResult();
    }

    private Task<Result<T>> WithScopeAsync<T>(Func<Guid, Task<Result<T>>> operation) =>
        files.ScopeId.Match(operation, error => Task.FromResult(Result<T>.Failure(error)));

    private Task<Result<T>> ExecuteAsync<T>(Func<DbConnection, CancellationToken, Task<T>> operation, CancellationToken token) =>
        Result.TryAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            return await operation(connection, ct);
        }, ClassifyFailure, token);

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A PDF report database operation failed.");
        return SqlErrorClassification.Classify(exception);
    }

    private static CommandDefinition Command(string procedure, object parameters, CancellationToken token) =>
        new(procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: token);

    private sealed record CreateResponse(int Code, byte[]? SourceVersion, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);
    private sealed record JobRow(Guid Id, long RequestId, byte[] SourceVersion, string Locale, string State, Guid? DocumentId,
        string? ErrorCode, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt)
    {
        public PdfReportJobDto ToDto() => new(Id, RequestId.ToString(CultureInfo.InvariantCulture), Convert.ToHexString(SourceVersion),
            Locale, State, DocumentId, ErrorCode, CreatedAt, ExpiresAt);
    }
}
