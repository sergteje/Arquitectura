using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>
/// Hangfire-backed failure alert queue. Honors the kill switch, deduplicates per failure key and
/// never throws into the request or logging path: a failed enqueue is logged and dropped.
/// </summary>
/// <param name="options">The email notification options.</param>
/// <param name="deduplicator">The in-memory deduplicator.</param>
/// <param name="scopeFactory">Creates a scope to resolve Hangfire's background job client.</param>
/// <param name="logger">The logger.</param>
public sealed class HangfireFailureAlertQueue(
    IOptions<EmailNotificationOptions> options,
    FailureAlertDeduplicator deduplicator,
    IServiceScopeFactory scopeFactory,
    ILogger<HangfireFailureAlertQueue> logger) : IFailureAlertQueue
{
    /// <inheritdoc />
    public void Enqueue(FailureAlert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        try
        {
            var settings = options.Value;
            if (!settings.Enabled)
            {
                return;
            }

            var window = TimeSpan.FromMinutes(Math.Max(1, settings.DeduplicationWindowMinutes));
            var decision = deduplicator.Register(alert, window);
            if (!decision.ShouldSend)
            {
                logger.LogDebug(
                    "Suppressed duplicate failure alert {Code} (occurrence {OccurrenceCount}).",
                    alert.Code,
                    decision.OccurrenceCount);
                return;
            }

            using var scope = scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetService<IBackgroundJobClient>();
            if (client is null)
            {
                logger.LogWarning(
                    "Background job processing is not configured; failure alert {Code} was not enqueued.",
                    alert.Code);
                return;
            }

            var payload = new FailureAlertEmail(
                alert.Code,
                alert.Type.ToString(),
                alert.Source,
                alert.StackFrame,
                alert.Method,
                alert.Path,
                alert.UserId,
                alert.CorrelationId,
                alert.TraceId,
                alert.OccurredAt,
                decision.OccurrenceCount);

            client.Enqueue<SendFailureAlertJob>(job => job.ExecuteAsync(payload));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Failure alert {Code} could not be enqueued.", alert.Code);
        }
    }
}
