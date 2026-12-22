namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>An email ready to be delivered.</summary>
/// <param name="Recipients">The recipient addresses.</param>
/// <param name="Subject">The subject line.</param>
/// <param name="HtmlBody">The HTML body.</param>
/// <param name="TextBody">The plain-text body.</param>
public sealed record EmailMessage(
    IReadOnlyList<string> Recipients,
    string Subject,
    string HtmlBody,
    string TextBody);

/// <summary>Sends a built email message.</summary>
public interface IEmailSender
{
    /// <summary>Sends the message.</summary>
    /// <param name="message">The email to send.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>A task that completes when the message was accepted by the SMTP server.</returns>
    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}
