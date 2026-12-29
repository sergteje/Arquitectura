using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace BuildingBlocks.Infrastructure.Notifications;

/// <summary>Rendered email parts.</summary>
/// <param name="Subject">The email subject.</param>
/// <param name="HtmlBody">The HTML body.</param>
/// <param name="TextBody">The plain-text body.</param>
public sealed record RenderedEmail(string Subject, string HtmlBody, string TextBody);

/// <summary>
/// Renders the embedded failure alert templates by replacing <c>{{Placeholder}}</c> tokens.
/// HTML output is encoded; plain-text output is not.
/// </summary>
public sealed class EmailTemplateRenderer
{
    private static readonly Regex PlaceholderPattern = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
    private static readonly Lazy<string> HtmlTemplate = new(() => LoadTemplate("failure-alert.html"));
    private static readonly Lazy<string> TextTemplate = new(() => LoadTemplate("failure-alert.txt"));
    private static readonly Lazy<string> JobLifecycleHtmlTemplate = new(() => LoadTemplate("job-lifecycle.html"));
    private static readonly Lazy<string> JobLifecycleTextTemplate = new(() => LoadTemplate("job-lifecycle.txt"));

    /// <summary>Renders the failure alert email.</summary>
    /// <param name="alert">The alert payload.</param>
    /// <returns>The subject, HTML body and text body.</returns>
    public RenderedEmail RenderFailureAlert(FailureAlertEmail alert)
    {
        ArgumentNullException.ThrowIfNull(alert);

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Code"] = alert.Code,
            ["Type"] = alert.Type,
            ["Source"] = alert.Source,
            ["StackFrame"] = alert.StackFrame ?? "n/a",
            ["Method"] = alert.Method ?? "n/a",
            ["Path"] = alert.Path ?? "n/a",
            ["UserId"] = alert.UserId?.ToString(CultureInfo.InvariantCulture) ?? "anonymous",
            ["CorrelationId"] = alert.CorrelationId ?? "n/a",
            ["TraceId"] = alert.TraceId ?? "n/a",
            ["OccurredAt"] = alert.OccurredAt.ToString("O", CultureInfo.InvariantCulture),
            ["OccurrenceCount"] = alert.OccurrenceCount.ToString(CultureInfo.InvariantCulture)
        };

        return new RenderedEmail(
            $"Failure alert: {alert.Code} ({alert.Source})",
            Render(HtmlTemplate.Value, values, htmlEncode: true),
            Render(TextTemplate.Value, values, htmlEncode: false));
    }

    /// <summary>Renders a background job lifecycle email.</summary>
    /// <param name="email">The job lifecycle payload.</param>
    /// <returns>The subject, HTML body and text body.</returns>
    public RenderedEmail RenderJobLifecycle(JobLifecycleEmail email)
    {
        ArgumentNullException.ThrowIfNull(email);
        var succeeded = string.Equals(email.Outcome, "Succeeded", StringComparison.OrdinalIgnoreCase);

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["JobId"] = email.JobId,
            ["JobType"] = email.JobType,
            ["Method"] = email.Method,
            ["Queue"] = email.Queue,
            ["Outcome"] = email.Outcome,
            ["OccurredAt"] = email.OccurredAt.ToString("O", CultureInfo.InvariantCulture),
            ["DurationMilliseconds"] = email.DurationMilliseconds?.ToString(CultureInfo.InvariantCulture) ?? "n/a",
            ["ExceptionType"] = email.ExceptionType ?? "n/a",
            ["OccurrenceCount"] = email.OccurrenceCount.ToString(CultureInfo.InvariantCulture),
            ["HeadingColor"] = succeeded ? "#15803d" : "#b91c1c"
        };

        return new RenderedEmail(
            $"Background job {email.Outcome.ToLowerInvariant()}: {email.JobType}.{email.Method} ({email.JobId})",
            Render(JobLifecycleHtmlTemplate.Value, values, htmlEncode: true),
            Render(JobLifecycleTextTemplate.Value, values, htmlEncode: false));
    }

    private static string Render(string template, IReadOnlyDictionary<string, string> values, bool htmlEncode) =>
        PlaceholderPattern.Replace(template, match =>
        {
            if (!values.TryGetValue(match.Groups[1].Value, out var value))
            {
                return match.Value;
            }

            return htmlEncode ? WebUtility.HtmlEncode(value) : value;
        });

    private static string LoadTemplate(string fileName)
    {
        var assembly = typeof(EmailTemplateRenderer).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Embedded email template '{fileName}' was not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
