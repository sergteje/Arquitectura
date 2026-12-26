using System.Data;
using System.Data.Common;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Persistence;
using BuildingBlocks.Infrastructure.Persistence;
using Dapper;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestOutboxRepository(IDbConnectionFactory connectionFactory, ILogger<LabRequestOutboxRepository> logger)
    : ILabRequestOutboxRepository
{
    public Task<Result<List<LabRequestOutboxEvent>>> ClaimAsync(int batchSize, int leaseSeconds, CancellationToken token) =>
        batchSize is < 1 or > 50 || leaseSeconds is < 10 or > 120
            ? Task.FromResult(Result<List<LabRequestOutboxEvent>>.Failure(LabRequestOutboxErrors.InvalidClaim()))
            : ExecuteAsync(async (connection, ct) =>
                (await connection.QueryAsync<LabRequestOutboxEvent>(new CommandDefinition("dbo.sp_LabRequestOutbox_Claim",
                    new { BatchSize = batchSize, LeaseSeconds = leaseSeconds }, commandType: CommandType.StoredProcedure,
                    cancellationToken: ct))).ToList(), token);

    public Task<Result<bool>> RecordReceiptAsync(Guid eventId, Guid leaseId, CancellationToken token) =>
        SettleAsync("dbo.sp_LabRequestOutbox_RecordReceipt", eventId, leaseId, token);
    public Task<Result<bool>> CompleteAsync(Guid eventId, Guid leaseId, CancellationToken token) =>
        SettleAsync("dbo.sp_LabRequestOutbox_Complete", eventId, leaseId, token);
    public Task<Result<bool>> FailAsync(Guid eventId, Guid leaseId, CancellationToken token) =>
        SettleAsync("dbo.sp_LabRequestOutbox_Fail", eventId, leaseId, token);

    private Task<Result<bool>> SettleAsync(string procedure, Guid eventId, Guid leaseId, CancellationToken token) =>
        ExecuteAsync((connection, ct) => connection.QuerySingleAsync<bool>(new CommandDefinition(procedure,
            new { EventId = eventId, LeaseId = leaseId }, commandType: CommandType.StoredProcedure, cancellationToken: ct)), token);

    private async Task<Result<T>> ExecuteAsync<T>(Func<DbConnection, CancellationToken, Task<T>> operation, CancellationToken token) =>
        await Result.TryAsync(async ct =>
        {
            await using var connection = connectionFactory.CreateConnection();
            await connection.OpenAsync(ct);
            return await operation(connection, ct);
        }, ClassifyFailure, token);

    private Error ClassifyFailure(Exception exception)
    {
        logger.LogError(exception, "A laboratory outbox infrastructure operation failed.");
        return SqlErrorClassification.Classify(exception);
    }
}
