using OpenTelemetry.Metrics;
using ResulTus;
using ResulTus.Diagnostics;

namespace Microsoft.Extensions.Hosting;

/// <summary>Initializes only the finite Result counter dimensions once the meter provider is listening.</summary>
internal sealed class ResultCounterInitialization(MeterProvider provider) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // DI resolves MeterProvider before startup. Do not record fake duration observations.
        ArgumentNullException.ThrowIfNull(provider);
        ResultMetrics.OutcomeCounter.Add(0L,
            new KeyValuePair<string, object?>(ResultMetrics.OutcomeTagName, ResultMetrics.SuccessOutcome));

        foreach (var category in Enum.GetNames<ErrorType>().Append("Unknown").Distinct(StringComparer.Ordinal))
        {
            ResultMetrics.OutcomeCounter.Add(0L,
                new KeyValuePair<string, object?>(ResultMetrics.OutcomeTagName, ResultMetrics.FailureOutcome),
                new KeyValuePair<string, object?>(ResultMetrics.ErrorTypeTagName, category));
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
