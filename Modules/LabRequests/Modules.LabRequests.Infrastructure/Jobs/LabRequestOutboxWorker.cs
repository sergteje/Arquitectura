using System.Diagnostics;
using BuildingBlocks.Infrastructure.Jobs;
using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Errors;
using Modules.LabRequests.Persistence;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.LabRequests.Infrastructure.Jobs;

/// <summary>Bounded local polling. Claim transaction is already committed before receiver execution.
/// Failures leave a durable retry/backoff; a crash or cancellation leaves a reclaimable lease.</summary>
public sealed class LabRequestOutboxWorker(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<LabRequestOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15), timeProvider);
        try
        {
            while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
            {
                var result = await Result.TryResultAsync(ct => DispatchAsync(ct), _ => LabRequestOutboxErrors.ConsumerFailed(), stoppingToken);
                if (result.TryGetError(out var error))
                    logger.LogWarning("Outbox dispatch returned {ErrorCode}; the next bounded pass will recover eligible events.", error.Code);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Hosted service shutdown is expected. Any claimed but unsettled event retains its
            // lease for recovery; do not mark it complete, fail it, or report a shutdown error.
        }
    }

    public async Task<Result> DispatchAsync(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var required = provider.GetServices<LabRequestOutboxConsumerRequirement>().Select(x => x.Name).ToArray();
        var consumers = provider.GetServices<ILabRequestOutboxConsumer>().OrderBy(x => x.Name, StringComparer.Ordinal).ToArray();
        // An absent, duplicate or undeclared receiver is a configuration failure, not successful delivery.
        if (required.Length == 0 || required.Any(string.IsNullOrWhiteSpace)
            || required.Distinct(StringComparer.Ordinal).Count() != required.Length
            || consumers.Length != required.Length
            || !consumers.Select(x => x.Name).SequenceEqual(required.OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal))
            return Result.Failure(LabRequestOutboxErrors.ConsumerConfiguration());

        var repository = provider.GetRequiredService<ILabRequestOutboxRepository>();
        var claimed = await repository.ClaimAsync(20, 120, token);
        return await claimed.Ensure(batch => batch is not null, () => LabRequestOutboxErrors.ConsumerFailed())
            .Match(batch => DispatchBatchAsync(batch, consumers, repository, token),
                error => Task.FromResult(Result.Failure(error)));
    }

    private async Task<Result> DispatchBatchAsync(List<LabRequestOutboxEvent> batch, ILabRequestOutboxConsumer[] consumers,
        ILabRequestOutboxRepository repository, CancellationToken token)
    {
        Error? firstFailure = null;
        foreach (var item in batch)
        {
            token.ThrowIfCancellationRequested();
            // The durable attempt is a new root, linked to the persisted origin when valid.
            // Never inherit a request/test polling context or let one attempt leak into the next.
            var previous = Activity.Current;
            Activity.Current = null;
            try
            {
                using var attempt = DurableJobTrace.StartConsumer("lab-request.outbox.consume", item.TraceParent);
                if (item.CorrelationId is { Length: 32 } && Guid.TryParseExact(item.CorrelationId, "N", out _))
                    attempt?.SetTag("lab.audit.correlation", item.CorrelationId);
                attempt?.SetTag("job.attempt", item.AttemptCount);
                var delivery = await ConsumeAsync(item, consumers, token);
                var settled = delivery.IsSuccess
                    ? await repository.CompleteAsync(item.EventId, item.LeaseId, token)
                    : await repository.FailAsync(item.EventId, item.LeaseId, token);
                if (delivery.TryGetError(out var deliveryError))
                {
                    attempt?.SetStatus(ActivityStatusCode.Error);
                    firstFailure ??= deliveryError;
                }
                if (settled.TryGetError(out var settleError))
                {
                    attempt?.SetStatus(ActivityStatusCode.Error);
                    firstFailure ??= settleError;
                }
                else if (!settled.TryGetValue(out var owned) || !owned)
                {
                    attempt?.SetStatus(ActivityStatusCode.Error);
                    firstFailure ??= LabRequestOutboxErrors.LeaseLost();
                }
            }
            finally
            {
                Activity.Current = previous;
            }
        }
        return firstFailure is { } failure ? Result.Failure(failure) : Result.Success();
    }

    private async Task<Result> ConsumeAsync(LabRequestOutboxEvent source, ILabRequestOutboxConsumer[] consumers, CancellationToken token)
    {
        foreach (var consumer in consumers)
        {
            var attempted = await Result.TryResultAsync(ct => consumer.ConsumeAsync(source, ct),
                _ => LabRequestOutboxErrors.ConsumerFailed(), token);
            // Log only a stable event identity, never receiver error payloads or sensitive context.
            var result = attempted
                .OnFailure(_ => logger.LogWarning("Outbox receiver did not complete event {EventId}.", source.EventId))
                .MapError(_ => LabRequestOutboxErrors.ConsumerFailed());
            if (result.IsFailure)
                return result;
        }
        return Result.Success();
    }
}
