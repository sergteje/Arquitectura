using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResulTus;
using ResulTus.Resilience;

namespace BuildingBlocks.Infrastructure.Behaviors;

/// <summary>
/// Builds the mediator resilience policy from configuration and applies the shared transient fault
/// classification and retry observation logging.
/// </summary>
public static class MediatorResiliencePolicy
{
    /// <summary>Configuration section bound to <see cref="ResilienceOptions"/>.</summary>
    public const string SectionName = "Resilience:Mediator";

    private const string LoggerCategory = "BuildingBlocks.Infrastructure.Behaviors.ResilienceBehavior";
    private const int DefaultRetryMaxAttempts = 3;
    private static readonly TimeSpan DefaultRetryBaseDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>Determines whether a failed request is transient and worth another attempt.</summary>
    /// <param name="requestError">The request failure.</param>
    /// <returns><c>true</c> when the failure is retryable.</returns>
    public static bool IsTransient(RequestError requestError) =>
        requestError.Error.Type is ErrorType.Failure or ErrorType.Timeout or ErrorType.Unexpected
        && !SqlErrorClassification.IsPermanent(requestError.Error);

    /// <summary>Builds one policy from configuration, with retry logging for the request type.</summary>
    /// <param name="services">The resolving service provider.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <param name="requestName">The request type name used in retry logs.</param>
    /// <returns>The configured resilience policy.</returns>
    public static ResiliencePolicy Create(
        IServiceProvider services,
        IConfiguration configuration,
        string requestName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(requestName);

        var options = new ResilienceOptions();
        configuration.GetSection(SectionName).Bind(options);
        options.RetryMaxAttempts ??= DefaultRetryMaxAttempts;
        options.RetryBaseDelay ??= DefaultRetryBaseDelay;
        options.RetryBackoffFactor ??= 2;

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(LoggerCategory);

        return new ResiliencePolicyBuilder()
            .Configure(options)
            .WithTransientClassifier(error => IsTransient(RequestError.From(error)))
            .OnRetry<RequestError>(attempt => logger.LogWarning(
                "Retry {RetryCount} of {MaxAttempts} for {RequestName} after a transient failure ({ErrorCode}) in {DelayMilliseconds}ms",
                attempt.Attempt,
                attempt.MaxAttempts,
                requestName,
                attempt.Error.Error.Code,
                attempt.Delay.TotalMilliseconds))
            .Build();
    }
}
