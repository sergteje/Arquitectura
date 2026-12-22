namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Options for failure alert emails, bound from <c>Notifications:Email</c>.</summary>
public sealed class EmailNotificationOptions
{
    /// <summary>The configuration section name.</summary>
    public const string SectionName = "Notifications:Email";

    /// <summary>Gets or sets the kill switch. When false nothing is enqueued or sent.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the SMTP host.</summary>
    public string Host { get; set; } = string.Empty;

    /// <summary>Gets or sets the SMTP port.</summary>
    public int Port { get; set; } = 587;

    /// <summary>Gets or sets the SMTP user name, when authentication is required.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Gets or sets the SMTP password, when authentication is required.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets the sender address.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>Gets or sets the recipient addresses.</summary>
    public string[] Recipients { get; set; } = [];

    /// <summary>Gets or sets the deduplication window in minutes.</summary>
    public int DeduplicationWindowMinutes { get; set; } = 15;
}
