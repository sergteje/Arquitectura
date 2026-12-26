using System.Diagnostics;
using BuildingBlocks.Abstractions.Mediator;
using ResulTus;
using ResulTus.Diagnostics;

namespace BuildingBlocks.Infrastructure.Behaviors;

/// <summary>
/// Publishes one span and one metric measurement per request through
/// <c>ResulTus.Diagnostics</c>.
/// </summary>
/// <remarks>
/// The measurement delegates to <c>MeasureValueTaskAsync</c> with the typed mediator result, the
/// <see cref="RequestError"/> projector and per-closed-request <see cref="ResultDiagnosticsOptions"/>,
/// preserving the <c>mediator.request</c> tag and the package's span/event/metric conventions.
/// </remarks>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type.</typeparam>
// Contract validation runs at -1000. Keep diagnostics outside even rejected requests.
[ResulTus.Mediator.PipelineBehavior(-1100)]
public sealed class DiagnosticsBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private const string RequestTag = "mediator.request";
    private static readonly string OperationName = $"mediator {typeof(TRequest).Name}";
    private static readonly ResultDiagnosticsOptions Options = new()
    {
        ActivityKind = ActivityKind.Internal,
        SuppressErrorMessages = true,
        Tags = [new KeyValuePair<string, object?>(RequestTag, typeof(TRequest).Name)]
    };

    /// <inheritdoc />
    public async ValueTask<Result<TResponse, RequestError>> Handle(
        TRequest request,
        ResulTus.Mediator.RequestHandlerDelegate<TRequest, Result<TResponse, RequestError>> next,
        CancellationToken cancellationToken)
    {
        var timed = await new Func<ValueTask<Result<TResponse, RequestError>>>(
                () => next(request, cancellationToken))
            .MeasureValueTaskAsync(
                OperationName,
                static requestError => requestError.Error,
                Options);

        return timed.Result;
    }
}
