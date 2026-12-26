using BuildingBlocks.Abstractions.Jobs;
using Microsoft.Extensions.Logging;
using Modules.Notifications.Persistence;
using Modules.Notifications.Contracts;
using ResulTus;
using ResulTus.Extensions;
using Modules.Notifications.Errors;

namespace Modules.Notifications.Infrastructure.Jobs;

public sealed class LabNotificationOutboxConsumer(IOrganizationNotificationRepository repository,
    INotificationWakePublisher wakePublisher, TimeProvider timeProvider, ILogger<LabNotificationOutboxConsumer> logger)
    : ILabRequestOutboxConsumer
{
    public const string ReceiverName = "lab-notifications";
    public string Name => ReceiverName;

    public async Task<Result> ConsumeAsync(LabRequestOutboxEvent source, CancellationToken cancellationToken)
    {
        // Never trust the event projection's recipient or entity; SQL loads the persisted source
        // and checks the current lease and grants in the durable receiver transaction.
        var result = await repository.ConsumeRequestEventAsync(source.EventId, source.LeaseId, cancellationToken);
        if (!result.TryGetValue(out var effect))
            return result.Match(_ => Result.Failure(OrganizationNotificationErrors.SourceInvalid()), Result.Failure);
        if (effect is null) return Result.Failure(OrganizationNotificationErrors.SourceInvalid());
        if (!effect.Created) return Result.Success(); // durable duplicate or skip
        if (effect.OrganizationId is not > 0 || effect.RecipientUserId is not > 0)
            return Result.Failure(OrganizationNotificationErrors.SourceInvalid());

        // The SQL insert+receipt is already committed. SignalR is an optional wake,
        // never the durable delivery. An I/O failure does not retry the committed effect.
        using var wakeDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(3), timeProvider);
        using var wakeCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, wakeDeadline.Token);
        try
        {
            var wake = await Result.TryAsync(ct => wakePublisher.WakeAsync(
                effect.OrganizationId.Value, effect.RecipientUserId.Value, ct),
                _ => OrganizationNotificationErrors.WakeFailed(), wakeCancellation.Token);
            cancellationToken.ThrowIfCancellationRequested();
            return wake.Bind(static value => value)
                .OnFailure(error => logger.LogWarning("A committed inbox notification could not send a wake hint ({ErrorCode}).", error.Code))
                .Recover(_ => Result.Success()); // Only the optional transport, after the durable SQL effect.
        }
        catch (OperationCanceledException) when (wakeDeadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Only the optional transport deadline is best-effort. Caller cancellation
            // propagates, leaving the durable receipt and lease for the worker's recovery.
            logger.LogWarning("A committed inbox notification wake timed out ({ErrorCode}).",
                OrganizationNotificationErrors.WakeFailed().Code);
        }
        return Result.Success();
    }
}
