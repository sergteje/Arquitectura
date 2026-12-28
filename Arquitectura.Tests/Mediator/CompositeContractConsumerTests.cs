using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modules.LabRequests.Contracts;
using Modules.LabRequests.Features;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Contracts.Mediator;
using ResulTus.Testing;
using ResulTus.Validation;
using Xunit;

namespace Arquitectura.Tests.Mediator;

/// <summary>Published composite validator through the actual request contract and failure mapper.
/// The scope-specific page-size policy exists only in this consumer fixture; no product rule is added.</summary>
public sealed class CompositeContractConsumerTests
{
    private const long Organization = 987654321;
    private const string PolicyCode = "FIXTURE_PAGE_LIMIT";
    private const string PolicyMessage = "Fixture policy rejected a requested page size.";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class ScopeProbe
    {
        public int PageLimit { get; set; } = 20;
        public Action? AfterShape { get; set; }
        public List<(string Step, ListLabRequestsQuery Request, CancellationToken Token)> Calls { get; } = [];
    }

    private sealed class ScopedShapeValidator(IContractValidator<ListLabRequestsQuery> shape, ScopeProbe probe)
    {
        public ValueTask<Result<ListLabRequestsQuery, ValidationErrors>> ValidateAsync(
            ListLabRequestsQuery request, CancellationToken token)
        {
            probe.Calls.Add(("shape", request, token));
            var outcome = shape.Validate(request);
            probe.AfterShape?.Invoke();
            return ValueTask.FromResult(outcome);
        }
    }

    private sealed class ScopedPagePolicyValidator(ScopeProbe probe)
    {
        public ValueTask<Result<ListLabRequestsQuery, ValidationErrors>> ValidateAsync(
            ListLabRequestsQuery request, CancellationToken token)
        {
            probe.Calls.Add(("policy", request, token));
            return ValueTask.FromResult(request.PageSize <= probe.PageLimit
                ? Result<ListLabRequestsQuery, ValidationErrors>.Success(request)
                : Result<ListLabRequestsQuery, ValidationErrors>.Failure(
                    new ValidationErrors([new ValidationIssue("PageSize", PolicyMessage, PolicyCode)])));
        }
    }

    private sealed class CaptureProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(Messages);
        public void Dispose() { }

        private sealed class CaptureLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter) =>
                messages.Add(formatter(state, exception));
        }
    }

    private static ServiceProvider CreateProvider(bool collectAll, CaptureProvider logs)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(logs));
        // Reuse the actual stateless module validator and Architecture's production failure mapper.
        services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(new ListLabRequestsValidator());
        services.AddScoped(_ => new ScopeProbe());
        services.AddScoped(sp => new ScopedShapeValidator(
            sp.GetRequiredService<IContractValidator<ListLabRequestsQuery>>(), sp.GetRequiredService<ScopeProbe>()));
        services.AddScoped(sp => new ScopedPagePolicyValidator(sp.GetRequiredService<ScopeProbe>()));
        // The composite and both delegate owners are resolved within each request's service scope.
        // The async registration takes precedence over the existing synchronous validator.
        services.AddScoped<IContractAsyncValidator<ListLabRequestsQuery>>(sp => new CompositeContractValidator<ListLabRequestsQuery>(
            [sp.GetRequiredService<ScopedShapeValidator>().ValidateAsync,
             sp.GetRequiredService<ScopedPagePolicyValidator>().ValidateAsync], collectAll));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static ContractValidationBehavior<ListLabRequestsQuery, Result<LabRequestPage, RequestError>> Behavior(
        IServiceProvider services) => new(services);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RealRequestPipeline_PreservesOrderedFailureAndNeverDispatches(bool collectAll)
    {
        var logs = new CaptureProvider();
        await using var provider = CreateProvider(collectAll, logs);
        await using var scope = provider.CreateAsyncScope();
        var probe = scope.ServiceProvider.GetRequiredService<ScopeProbe>();
        var request = new ListLabRequestsQuery(Organization, 0, 21);
        var dispatched = false;
        var result = await Behavior(scope.ServiceProvider).Handle(request, (_, _) =>
        {
            dispatched = true;
            return ValueTask.FromResult(Result<LabRequestPage, RequestError>.Success(new([], 0, 1, 21)));
        }, Token);

        var failure = result.ShouldFail();
        Assert.Equal("VALIDATION_ERROR", failure.Error.Code);
        var issues = Assert.IsType<ValidationErrors>(failure.ValidationErrors).Issues;
        Assert.Equal(collectAll ? 2 : 1, issues.Count);
        Assert.Equal("Page", issues[0].Field);
        Assert.Equal("Contract.InclusiveBetween", issues[0].Code);
        if (collectAll)
            Assert.Equal(new ValidationIssue("PageSize", PolicyMessage, PolicyCode), issues[1]);
        Assert.Equal(collectAll ? new[] { "shape", "policy" } : new[] { "shape" }, probe.Calls.Select(call => call.Step));
        Assert.All(probe.Calls, call =>
        {
            Assert.Same(request, call.Request);
            Assert.Equal(Token, call.Token);
        });
        Assert.False(dispatched);

        var log = Assert.Single(logs.Messages.Where(message => message.Contains("Validation rejected", StringComparison.Ordinal)));
        Assert.Contains(nameof(ListLabRequestsQuery), log);
        Assert.Contains("Page", log);
        if (collectAll) Assert.Contains("PageSize", log);
        else Assert.DoesNotContain("PageSize", log);
        Assert.DoesNotContain(Organization.ToString(System.Globalization.CultureInfo.InvariantCulture), log);
        Assert.DoesNotContain(PolicyMessage, log);
        Assert.DoesNotContain(PolicyCode, log);
    }

    [Fact]
    public async Task IndependentScopes_ResolveDistinctDelegateOwnersAndOnlySuccessfulRequestDispatches()
    {
        var logs = new CaptureProvider();
        await using var provider = CreateProvider(collectAll: true, logs);
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        var firstProbe = first.ServiceProvider.GetRequiredService<ScopeProbe>();
        var secondProbe = second.ServiceProvider.GetRequiredService<ScopeProbe>();
        secondProbe.PageLimit = 50;
        Assert.NotSame(firstProbe, secondProbe);
        Assert.NotSame(first.ServiceProvider.GetRequiredService<ScopedShapeValidator>(),
            second.ServiceProvider.GetRequiredService<ScopedShapeValidator>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<ScopedPagePolicyValidator>(),
            second.ServiceProvider.GetRequiredService<ScopedPagePolicyValidator>());

        var request = new ListLabRequestsQuery(Organization, 1, 21);
        var page = new LabRequestPage([], 0, request.Page, request.PageSize);
        var dispatched = 0;
        ValueTask<Result<LabRequestPage, RequestError>> Next(ListLabRequestsQuery value, CancellationToken token)
        {
            Assert.Same(request, value);
            Assert.Equal(Token, token);
            dispatched++;
            return ValueTask.FromResult(Result<LabRequestPage, RequestError>.Success(page));
        }

        var rejected = await Behavior(first.ServiceProvider).Handle(request, Next, Token);
        var accepted = await Behavior(second.ServiceProvider).Handle(request, Next, Token);
        var failure = rejected.ShouldFail();
        Assert.Equal("VALIDATION_ERROR", failure.Error.Code);
        Assert.Equal(new ValidationIssue("PageSize", PolicyMessage, PolicyCode),
            Assert.Single(Assert.IsType<ValidationErrors>(failure.ValidationErrors).Issues));
        Assert.Same(page, accepted.ShouldSucceed());
        Assert.Equal(1, dispatched);
        Assert.Equal(new[] { "shape", "policy" }, firstProbe.Calls.Select(call => call.Step));
        Assert.Equal(new[] { "shape", "policy" }, secondProbe.Calls.Select(call => call.Step));
        Assert.Single(logs.Messages.Where(message => message.Contains("Validation rejected", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task RealPipeline_CancellationBetweenScopedDelegatesPropagatesWithoutDispatchOrFailureLog()
    {
        var logs = new CaptureProvider();
        await using var provider = CreateProvider(collectAll: true, logs);
        await using var scope = provider.CreateAsyncScope();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var probe = scope.ServiceProvider.GetRequiredService<ScopeProbe>();
        probe.AfterShape = cancellation.Cancel;
        var request = new ListLabRequestsQuery(Organization, 1, 21);
        var dispatched = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Behavior(scope.ServiceProvider).Handle(request, (_, _) =>
            {
                dispatched = true;
                return ValueTask.FromResult(Result<LabRequestPage, RequestError>.Success(new([], 0, 1, 21)));
            }, cancellation.Token));

        var call = Assert.Single(probe.Calls);
        Assert.Equal("shape", call.Step);
        Assert.Same(request, call.Request);
        Assert.Equal(cancellation.Token, call.Token);
        Assert.False(dispatched);
        Assert.DoesNotContain(logs.Messages, message => message.Contains("Validation rejected", StringComparison.Ordinal));
    }
}
