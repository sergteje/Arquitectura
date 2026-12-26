using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modules.Documents.Persistence;
using ResulTus;

namespace Modules.Documents.Infrastructure.Jobs;

/// <summary>One bounded, retryable reclamation pass per minute. Never deletes files when metadata cannot be verified.</summary>
public sealed class DocumentRecoveryService(IServiceScopeFactory scopes, ILogger<DocumentRecoveryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var result = await RecoverAsync(stoppingToken);
            if (result.TryGetError(out var error))
                logger.LogWarning("Document recovery pass returned {ErrorCode}; retrying next pass.", error.Code);
        }
    }

    public async Task<Result> RecoverAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IDocumentRepository>();
        var files = scope.ServiceProvider.GetRequiredService<IPrivateDocumentFileStore>();
        var result = await repository.ClaimCleanupAsync(token);
        return await result.Match(batch => RecoverBatchAsync(batch, repository, files, token),
            error => Task.FromResult(Result.Failure(error)));
    }

    private static async Task<Result> RecoverBatchAsync(List<Guid>? batch, IDocumentRepository repository,
        IPrivateDocumentFileStore files, CancellationToken token)
    {
        if (batch is null)
            return Result.Failure(DocumentFileErrors.StorageFailed());

        Error? firstFailure = null;
        foreach (var id in batch)
        {
            token.ThrowIfCancellationRequested();
            var deleted = files.Delete(id);
            if (deleted.TryGetError(out var deleteError))
            {
                firstFailure ??= deleteError;
                continue;
            }

            var forgotten = await repository.ForgetAsync(id, token);
            if (forgotten.TryGetError(out var forgetError))
                firstFailure ??= forgetError;
            else if (!forgotten.TryGetValue(out var done) || !done)
                firstFailure ??= DocumentFileErrors.StorageFailed();
        }

        // Publication always follows a durable reservation. A generated ID with no row
        // and a file at least one hour old cannot belong to a live two-minute upload.
        var candidates = files.FindAgedFiles(DateTimeOffset.UtcNow.AddHours(-1), 100);
        if (candidates.TryGetError(out var candidatesError))
            return Result.Failure(candidatesError);
        if (!candidates.TryGetValue(out var aged) || aged is null)
            return Result.Failure(DocumentFileErrors.StorageFailed());

        foreach (var id in aged)
        {
            token.ThrowIfCancellationRequested();
            var exists = await repository.ExistsAsync(id, token);
            if (exists.TryGetError(out var existsError))
                return Result.Failure(existsError);
            if (!exists.TryGetValue(out var present))
                return Result.Failure(DocumentFileErrors.StorageFailed());
            if (!present)
            {
                var orphanDeleted = files.Delete(id);
                if (orphanDeleted.TryGetError(out var orphanError))
                    firstFailure ??= orphanError;
            }
        }

        return firstFailure is { } failure ? Result.Failure(failure) : Result.Success();
    }
}
