using System.Data;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.Organizations.Contracts;
using Modules.Organizations.Errors;
using Modules.Organizations.Infrastructure.DependencyInjection;
using Modules.Organizations.Persistence;
using ResulTus;

namespace Modules.Organizations.Infrastructure.Persistence;

public sealed class OrganizationJobPanelRepository(IDbConnectionFactory connections, IEnumerable<IPdfReportJobScope> stores,
    OrganizationJobPanelOptions options, ILogger<OrganizationJobPanelRepository> logger) : IOrganizationJobPanelRepository
{
    public Task<Result<OrganizationJobPage>> ListAsync(long organizationId, int ownerId, int page, int pageSize, CancellationToken token) =>
        Scope().Match(scope => ListAtScopeAsync(scope, organizationId, ownerId, page, pageSize, token),
            error => Task.FromResult(Result<OrganizationJobPage>.Failure(error)));

    private async Task<Result<OrganizationJobPage>> ListAtScopeAsync(Guid? storageScope, long organizationId, int ownerId, int page, int pageSize, CancellationToken token)
    {
        var result = await Result.TryAsync(async ct =>
        {
            await using var connection = connections.CreateConnection();
            await connection.OpenAsync(ct);
            using var batch = await connection.QueryMultipleAsync(Command("dbo.sp_OrganizationJobs_List", new
            {
                StorageScope = storageScope, OrganizationId = organizationId, OwnerUserId = ownerId, Page = page, PageSize = pageSize
            }, ct));
            var header = await batch.ReadSingleAsync<JobPageHeader>();
            var rows = (await batch.ReadAsync<OrganizationJobItem>()).ToList();
            return header.Code switch
            {
                0 when header.TotalCount >= rows.Count && rows.Count <= pageSize =>
                    Result<OrganizationJobPage>.Success(new(rows, page, pageSize, header.TotalCount)),
                1 => Result<OrganizationJobPage>.Failure(OrganizationErrors.NotAvailable()),
                2 => Result<OrganizationJobPage>.Failure(OrganizationErrors.Forbidden()),
                3 => Result<OrganizationJobPage>.Failure(OrganizationJobErrors.Invalid()),
                _ => Result<OrganizationJobPage>.Failure(CommonErrors.DatabaseError())
            };
        }, ClassifyFailure, token);
        return result.Match(value => value, Result<OrganizationJobPage>.Failure);
    }

    public Task<Result> CancelPdfAsync(long organizationId, int ownerId, Guid id, CancellationToken token) =>
        Scope().Match(scope => scope is { } storageScope
            ? CancelAtScopeAsync(storageScope, organizationId, ownerId, id, token)
            : Task.FromResult(Result.Failure(OrganizationJobErrors.NotAvailable())),
            error => Task.FromResult(Result.Failure(error)));

    private async Task<Result> CancelAtScopeAsync(Guid storageScope, long organizationId, int ownerId, Guid id, CancellationToken token)
    {
        var result = await Result.TryAsync(async ct =>
        {
            await using var connection = connections.CreateConnection();
            await connection.OpenAsync(ct);
            // Same feature-owned cancellation operation and fence, with extra panel permissions.
            return await connection.QuerySingleAsync<int>(Command("dbo.sp_PdfReport_Cancel", new
            {
                StorageScope = storageScope, OrganizationId = organizationId, OwnerUserId = ownerId,
                Id = id, RequirePanelPermissions = true
            }, ct));
        }, ClassifyFailure, token);
        return result.Match(code => code switch
        {
            0 => Result.Success(),
            1 => Result.Failure(OrganizationJobErrors.NotAvailable()),
            2 => Result.Failure(OrganizationJobErrors.Conflict()),
            _ => Result.Failure(CommonErrors.DatabaseError())
        }, Result.Failure);
    }

    private Result<Guid?> Scope()
    {
        if (!options.IncludeReports)
            return Result<Guid?>.Success(null);
        var candidates = stores.Take(2).ToArray();
        return candidates.Length == 1
            ? candidates[0].ScopeId.Match(scope => Result<Guid?>.Success(scope), Result<Guid?>.Failure)
            : Result<Guid?>.Failure(DocumentFileErrors.StorageFailed());
    }

    private Error ClassifyFailure(Exception exception)
    {
        var error = SqlErrorClassification.Classify(exception);
        logger.LogWarning("Organization job database operation failed ({ErrorCode}).", error.Code);
        return error;
    }

    private static CommandDefinition Command(string procedure, object parameters, CancellationToken token) =>
        new(procedure, parameters, commandType: CommandType.StoredProcedure, cancellationToken: token);

    private sealed record JobPageHeader(int Code, long TotalCount);
}
