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
        public List<(LogLevel Level, string Text, KeyValuePair<string, object?>[] Fields)> Entries { get; } = [];
        public ILogger CreateLogger(string categoryName) => new CaptureLogger(this);
        public void Dispose() { }

        private sealed class CaptureLogger(CaptureProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                provider.Messages.Add(message);
                provider.Entries.Add((logLevel, message,
                    state is IEnumerable<KeyValuePair<string, object?>> fields ? fields.ToArray() : []));
            }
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

        var log = Assert.Single(logs.Messages, message => message.Contains("Validation rejected", StringComparison.Ordinal));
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
        Assert.Single(logs.Messages, message => message.Contains("Validation rejected", StringComparison.Ordinal));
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

    [Fact]
    public void RegistrationOverloadsRejectNullArgumentsAtPublicBoundary()
    {
        IServiceCollection services = new ServiceCollection();
        IContractValidator<ListLabRequestsQuery> shape = new ListLabRequestsValidator();
        Func<IServiceProvider, IContractValidator<ListLabRequestsQuery>> factory = _ => shape;
        IContractAsyncValidator<ListLabRequestsQuery> asyncValidator = new RejectingAsyncValidator(new ValidationErrors(
            [new ValidationIssue("Page", "fixture", "FIXTURE")]));

        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            BuildingBlocks.Infrastructure.DependencyInjection.ContractValidationServiceCollectionExtensions.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(null!, shape)).ParamName);
        Assert.Equal("validator", Assert.Throws<ArgumentNullException>(() =>
            services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>((IContractValidator<ListLabRequestsQuery>)null!)).ParamName);
        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            BuildingBlocks.Infrastructure.DependencyInjection.ContractValidationServiceCollectionExtensions.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(null!, factory)).ParamName);
        Assert.Equal("validatorFactory", Assert.Throws<ArgumentNullException>(() =>
            services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>((Func<IServiceProvider, IContractValidator<ListLabRequestsQuery>>)null!)).ParamName);
        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            BuildingBlocks.Infrastructure.DependencyInjection.ContractValidationServiceCollectionExtensions.AddContractAsyncRequestValidation<ListLabRequestsQuery, LabRequestPage>(null!, asyncValidator)).ParamName);
        Assert.Equal("validator", Assert.Throws<ArgumentNullException>(() =>
            services.AddContractAsyncRequestValidation<ListLabRequestsQuery, LabRequestPage>(null!)).ParamName);
        Assert.Empty(services);
    }

    [Fact]
    public async Task FactoryRegistrationResolvesSingletonAndMapsRealValidationFailure()
    {
        var logs = new CaptureProvider();
        IServiceCollection services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(logs));
        var validator = new ListLabRequestsValidator();
        services.AddSingleton(validator);
        var calls = 0;
        var returned = services.AddContractRequestValidation<ListLabRequestsQuery, LabRequestPage>(provider =>
        {
            calls++;
            return provider.GetRequiredService<ListLabRequestsValidator>();
        });
        Assert.Same(services, returned);

        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        Assert.Same(validator, first.ServiceProvider.GetRequiredService<IContractValidator<ListLabRequestsQuery>>());
        Assert.Same(validator, second.ServiceProvider.GetRequiredService<IContractValidator<ListLabRequestsQuery>>());
        Assert.Equal(1, calls);
        Assert.Same(
            first.ServiceProvider.GetRequiredService<IContractValidationFailureMapper<ListLabRequestsQuery, Result<LabRequestPage, RequestError>>>(),
            second.ServiceProvider.GetRequiredService<IContractValidationFailureMapper<ListLabRequestsQuery, Result<LabRequestPage, RequestError>>>());

        var dispatched = false;
        var result = await Behavior(first.ServiceProvider).Handle(new ListLabRequestsQuery(Organization, 0, 20),
            (_, _) =>
            {
                dispatched = true;
                return ValueTask.FromResult(Result<LabRequestPage, RequestError>.Success(new([], 0, 1, 20)));
            }, Token);
        var failure = result.ShouldFail();
        Assert.Equal("VALIDATION_ERROR", failure.Error.Code);
        Assert.Equal("Page", Assert.Single(Assert.IsType<ValidationErrors>(failure.ValidationErrors).Issues).Field);
        Assert.False(dispatched);
    }

    [Fact]
    public async Task AsyncRegistrationPreservesIssuesAndLogsOnlyDistinctDelimitedFieldNames()
    {
        const string privateMarker = "fixture-private-rejected-value";
        var issues = new ValidationErrors([
            new ValidationIssue("Page", privateMarker, "FIXTURE_ONE"),
            new ValidationIssue("Page", privateMarker, "FIXTURE_TWO"),
            new ValidationIssue("PageSize", privateMarker, "FIXTURE_THREE")
        ]);
        var validator = new RejectingAsyncValidator(issues);
        var logs = new CaptureProvider();
        IServiceCollection services = new ServiceCollection();
        services.AddLogging(builder => builder.AddProvider(logs));
        Assert.Same(services, services.AddContractAsyncRequestValidation<ListLabRequestsQuery, LabRequestPage>(validator));
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var first = provider.CreateAsyncScope();
        await using var second = provider.CreateAsyncScope();
        Assert.Same(validator, first.ServiceProvider.GetRequiredService<IContractAsyncValidator<ListLabRequestsQuery>>());
        Assert.Same(validator, second.ServiceProvider.GetRequiredService<IContractAsyncValidator<ListLabRequestsQuery>>());

        var request = new ListLabRequestsQuery(Organization, 0, 0);
        var dispatched = false;
        var result = await Behavior(first.ServiceProvider).Handle(request, (_, _) =>
        {
            dispatched = true;
            return ValueTask.FromResult(Result<LabRequestPage, RequestError>.Success(new([], 0, 1, 20)));
        }, Token);
        Assert.False(dispatched);
        var failure = result.ShouldFail();
        Assert.Equal("VALIDATION_ERROR", failure.Error.Code);
        Assert.Equal(issues.Issues, Assert.IsType<ValidationErrors>(failure.ValidationErrors).Issues);
        var entry = Assert.Single(logs.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(entry.Fields, pair => pair.Key == "RequestName" && Equals(pair.Value, nameof(ListLabRequestsQuery)));
        Assert.Contains(entry.Fields, pair => pair.Key == "ValidationErrorCount" && Equals(pair.Value, 3));
        Assert.Contains(entry.Fields, pair => pair.Key == "ValidationFields" && Equals(pair.Value, "Page, PageSize"));
        Assert.DoesNotContain(privateMarker, entry.Text);
        Assert.DoesNotContain(entry.Fields, pair => pair.Value?.ToString()?.Contains(privateMarker, StringComparison.Ordinal) == true);
    }

    private sealed class RejectingAsyncValidator(ValidationErrors errors) : IContractAsyncValidator<ListLabRequestsQuery>
    {
        public ValueTask<Result<ListLabRequestsQuery, ValidationErrors>> ValidateAsync(ListLabRequestsQuery instance,
            CancellationToken cancellationToken) => ValueTask.FromResult(Result<ListLabRequestsQuery, ValidationErrors>.Failure(errors));
    }
}
