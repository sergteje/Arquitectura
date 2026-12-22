using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Infrastructure.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Arquitectura.Host.Web.Notifications;

/// <summary>Hangfire job that renders and sends a failure alert email.</summary>
/// <param name="sender">The email sender.</param>
/// <param name="renderer">The template renderer.</param>
/// <param name="options">The email notification options.</param>
/// <param name="logger">The logger.</param>
public sealed class SendFailureAlertJob(
    IEmailSender sender,
    EmailTemplateRenderer renderer,
    IOptions<EmailNotificationOptions> options,
    ILogger<SendFailureAlertJob> logger)
{
    /// <summary>Renders and sends the alert. Throws on failure so Hangfire retries are visible.</summary>
    /// <param name="alert">The alert payload.</param>
    /// <returns>A task that completes when the email was sent.</returns>
    [BackgroundJobRetry(Attempts = 3)]
    [BackgroundJobEventExcluded]
    public async Task ExecuteAsync(FailureAlertEmail alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        var settings = options.Value;
        var eventKind = NotificationEventKind.FailureAlert;

        if (!settings.Enabled || !settings.IsEventEnabled(eventKind))
        {
            logger.LogDebug("Failure alert {Code} skipped because notifications are disabled.", alert.Code);
            return;
        }

        var rendered = renderer.RenderFailureAlert(alert);
        var message = new EmailMessage(
            settings.ResolveRecipients(eventKind).ToList(),
            rendered.Subject,
            rendered.HtmlBody,
            rendered.TextBody);

        await sender.SendAsync(message);
        logger.LogInformation(
            "Failure alert {Code} sent to {RecipientCount} recipients.",
            alert.Code,
            message.Recipients.Count);
    }
}
