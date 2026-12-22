using System.Linq.Expressions;
using BuildingBlocks.Abstractions.Jobs;
using Hangfire;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Infrastructure.Jobs;

/// <summary>Hangfire-backed <see cref="IBackgroundJobQueue"/>.</summary>
/// <param name="scopeFactory">Creates a scope to resolve Hangfire's background job client.</param>
public sealed class HangfireBackgroundJobQueue(IServiceScopeFactory scopeFactory) : IBackgroundJobQueue
{
    /// <inheritdoc />
    public string Enqueue<TJob>(Expression<Func<TJob, Task>> methodCall)
    {
        ArgumentNullException.ThrowIfNull(methodCall);

        using var scope = scopeFactory.CreateScope();
        var client = scope.ServiceProvider.GetService<IBackgroundJobClient>()
            ?? throw new InvalidOperationException("Background job processing is not configured.");

        return client.Enqueue<TJob>(methodCall);
    }
}
