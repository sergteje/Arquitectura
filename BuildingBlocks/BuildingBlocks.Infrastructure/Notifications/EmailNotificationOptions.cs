namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>The notification event families that can have their own recipient list.</summary>
public enum NotificationEventKind
{
    /// <summary>Actionable application failures (mediator results and unhandled exceptions).</summary>
    FailureAlert,

    /// <summary>Background jobs that completed successfully.</summary>
    JobSucceeded,

    /// <summary>Background jobs that failed after retries.</summary>
    JobFailed
}

/// <summary>
/// Optional per-event recipient overrides, bound from <c>Notifications:Email:EventRecipients</c>.
/// A <c>null</c> list falls back to the global <see cref="EmailNotificationOptions.Recipients"/>; an
/// explicitly empty array disables that event type.
/// </summary>
public sealed class NotificationEventRecipients
{
    /// <summary>Gets or sets recipients for actionable failure alerts.</summary>
    public string[]? FailureAlert { get; set; }

    /// <summary>Gets or sets recipients for succeeded background jobs.</summary>
    public string[]? JobSucceeded { get; set; }

    /// <summary>Gets or sets recipients for failed background jobs.</summary>
    public string[]? JobFailed { get; set; }
}

/// <summary>Options for notification emails, bound from <c>Notifications:Email</c>.</summary>
public sealed class EmailNotificationOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "Notifications:Email";

    /// <summary>Gets or sets the kill switch. When false nothing is enqueued or sent.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the SMTP host.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Gets or sets the SMTP port. Port 465 uses implicit TLS; all other ports require STARTTLS.</summary>
    public int Port { get; set; } = 587;

    /// <summary>Gets or sets the SMTP user name, when authentication is required.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets the SMTP password, when authentication is required.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the sender address.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>Gets or sets the default recipient addresses used when an event has no override.</summary>
    public string[] Recipients { get; set; } = [];

    /// <summary>Gets or sets optional per-event recipient overrides.</summary>
    public NotificationEventRecipients EventRecipients { get; set; } = new();

    /// <summary>Gets or sets the deduplication window in minutes for failure alerts.</summary>
    public int DeduplicationWindowMinutes { get; set; } = 15;

    /// <summary>Gets or sets the digest window in minutes for background job lifecycle events.</summary>
    public int JobEventWindowMinutes { get; set; } = 60;

    /// <summary>
    /// Gets or sets a value indicating whether deduplication uses the shared Redis store. Defaults
    /// to <c>false</c> (in-memory per process); enable it when more than one API instance runs.
    /// </summary>
    public bool UseSharedDeduplication { get; set; }

    /// <summary>Resolves the recipient list for an event type.</summary>
    /// <param name="kind">The event type.</param>
    /// <returns>The event-specific list when configured, otherwise <see cref="Recipients"/>.</returns>
    public IReadOnlyList<string> ResolveRecipients(NotificationEventKind kind)
    {
        var specific = SpecificRecipients(kind);
        return specific ?? Recipients;
    }

    /// <summary>Checks whether an event type is enabled by its recipient configuration.</summary>
    /// <param name="kind">The event type.</param>
    /// <returns>
    /// <c>false</c> only when the event has an explicitly empty recipient override; otherwise
    /// <c>true</c>.
    /// </returns>
    public bool IsEventEnabled(NotificationEventKind kind)
    {
        var specific = SpecificRecipients(kind);
        return specific is null || specific.Length > 0;
    }

    private string[]? SpecificRecipients(NotificationEventKind kind) => kind switch
    {
        NotificationEventKind.FailureAlert => EventRecipients.FailureAlert,
        NotificationEventKind.JobSucceeded => EventRecipients.JobSucceeded,
        NotificationEventKind.JobFailed => EventRecipients.JobFailed,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown notification event kind.")
    };
}
