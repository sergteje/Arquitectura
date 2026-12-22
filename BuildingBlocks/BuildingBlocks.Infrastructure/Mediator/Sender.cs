using BuildingBlocks.Abstractions.Mediator;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Mediator;

/// <summary>
/// Thin adapter from the application-owned <see cref="ISender"/> to the source-generated
/// <see cref="ResulTus.Mediator.IMediator"/>; dispatch stays reflection-free.
/// </summary>
/// <param name="mediator">The generated mediator.</param>
public sealed class Sender(ResulTus.Mediator.IMediator mediator) : ISender
{
    /// <inheritdoc />
    public async Task<Result<TResponse, RequestError>> Send<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await mediator
            .Send<Result<TResponse, RequestError>>(request, cancellationToken)
            .ConfigureAwait(false);
    }
}
