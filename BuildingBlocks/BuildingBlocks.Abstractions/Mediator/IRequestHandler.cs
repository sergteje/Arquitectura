using ResulTus;

namespace BuildingBlocks.Abstractions.Mediator;

/// <summary>
/// Handles one <typeparamref name="TRequest"/> and produces a
/// <see cref="Result{TResponse, RequestError}"/> through the <c>ResulTus.Mediator</c> handler
/// contract.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The success payload type produced by the handler.</typeparam>
public interface IRequestHandler<TRequest, TResponse>
    : ResulTus.Mediator.IRequestHandler<TRequest, Result<TResponse, RequestError>>
    where TRequest : IRequest<TResponse>
{
}
