using ResulTus;

namespace BuildingBlocks.Abstractions.Mediator;

/// <summary>
/// A request that produces a <typeparamref name="TResponse"/>. The response crosses the
/// <c>ResulTus.Mediator</c> contract as <see cref="Result{TResponse}"/> with the typed
/// <see cref="RequestError"/>.
/// </summary>
/// <typeparam name="TResponse">The success payload produced by the handler.</typeparam>
public interface IRequest<TResponse> : ResulTus.Mediator.IRequest<Result<TResponse, RequestError>>
{
}

/// <summary>
/// A request that changes state. Semantically a command, structurally an <see cref="IRequest{TResponse}"/>.
/// </summary>
/// <typeparam name="TResponse">The success payload produced by the handler.</typeparam>
public interface ICommand<TResponse> : IRequest<TResponse>
{
}

/// <summary>
/// A request that only reads state. Semantically a query, structurally an <see cref="IRequest{TResponse}"/>.
/// </summary>
/// <typeparam name="TResponse">The success payload produced by the handler.</typeparam>
public interface IQuery<TResponse> : IRequest<TResponse>
{
}
