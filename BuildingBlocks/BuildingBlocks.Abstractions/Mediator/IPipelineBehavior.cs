using ResulTus;

namespace BuildingBlocks.Abstractions.Mediator;

/// <summary>
/// A cross-cutting step wrapped around a request handler. Behaviors run in ascending
/// <c>[PipelineBehavior(order)]</c> order: the lower order is the outermost step. The
/// <c>ResulTus.Mediator</c> source generator closes the open generic behavior against each
/// handler's <see cref="Result{TResponse, RequestError}"/> response template.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type.</typeparam>
public interface IPipelineBehavior<TRequest, TResponse>
    : ResulTus.Mediator.IPipelineBehavior<TRequest, Result<TResponse, RequestError>>
    where TRequest : IRequest<TResponse>
{
}
