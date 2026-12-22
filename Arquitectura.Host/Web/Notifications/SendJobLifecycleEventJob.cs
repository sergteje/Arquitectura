using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>Hangfire job that renders and sends a background job lifecycle email.</summary>
/// <param name="sender">The email sender.</param>
/// <param name="renderer">The template renderer.</param>
/// <param name="options">The email notification options.</param>
/// <param name="logger">The logger.</param>
public sealed class SendJobLifecycleEventJob(
    IEmailSender sender,
    EmailTemplateRenderer renderer,
    IOptions<EmailNotificationOptions> options,
    ILogger<SendJobLifecycleEventJob> logger)
{
    /// <summary>Renders and sends the job event. Throws on failure so Hangfire retries are visible.</summary>
    /// <param name="email">The job lifecycle payload.</param>
    /// <returns>A task that completes when the email was sent.</returns>
    [BackgroundJobRetry(Attempts = 3)]
    [BackgroundJobEventExcluded]
    public async Task ExecuteAsync(JobLifecycleEmail email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var settings = options.Value;
        var eventKind = string.Equals(email.Outcome, nameof(JobLifecycleOutcome.Succeeded), StringComparison.OrdinalIgnoreCase)
            ? NotificationEventKind.JobSucceeded
            : NotificationEventKind.JobFailed;

        if (!settings.Enabled || !settings.IsEventEnabled(eventKind))
        {
            logger.LogDebug(
                "Job lifecycle notification {JobType}.{Method} skipped because notifications are disabled.",
                email.JobType,
                email.Method);
            return;
        }

        var rendered = renderer.RenderJobLifecycle(email);
        var message = new EmailMessage(
            settings.ResolveRecipients(eventKind).ToList(),
            rendered.Subject,
            rendered.HtmlBody,
            rendered.TextBody);

        await sender.SendAsync(message);
        logger.LogInformation(
            "Job lifecycle notification for {JobType}.{Method} ({Outcome}) sent to {RecipientCount} recipients.",
            email.JobType,
            email.Method,
            email.Outcome,
            message.Recipients.Count);
    }
}
