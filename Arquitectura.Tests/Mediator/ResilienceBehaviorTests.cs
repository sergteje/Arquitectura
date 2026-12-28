using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using BuildingBlocks.Infrastructure.DependencyInjection;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ResulTus;
using ResulTus.Resilience;
using ResulTus.Resilience.DependencyInjection;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

/// <summary>
/// The retry contract: a failure that another attempt cannot fix is answered immediately, while an
/// infrastructure failure keeps being retried.
/// </summary>
public class ResilienceBehaviorTests
{
    private sealed record ProbeRequest : IRequest<string>, IResilientRequest;

    private sealed record OtherProbeRequest : IRequest<string>, IResilientRequest;

    private sealed record NonIdempotentRequest : IRequest<string>;

    private static ServiceProvider CreateProvider(string? retryMaxAttempts = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["Resilience:Mediator:RetryBaseDelay"] = "00:00:00.001"
        };
        if (retryMaxAttempts is not null)
        {
            values["Resilience:Mediator:RetryMaxAttempts"] = retryMaxAttempts;
        }

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddMediatorResilience(configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Runs the behavior until the delegate succeeds at <paramref name="succeedAt"/> or the policy gives
    /// up, and reports how many times the pipeline ran.
    /// </summary>
    private static async Task<int> CallsAsync<TRequest>(
        TRequest request,
        Error error,
        int succeedAt = int.MaxValue)
        where TRequest : IRequest<string>
    {
        var calls = 0;
        using var provider = CreateProvider();
        var behavior = new ResilienceBehavior<TRequest, string>(
            NullLogger<ResilienceBehavior<TRequest, string>>.Instance,
            provider);

        var result = await behavior.Handle(
            request,
            (_, _) =>
            {
                calls++;
                return ValueTask.FromResult(calls >= succeedAt
                    ? Result<string, RequestError>.Success("ok")
                    : Result<string, RequestError>.Failure(RequestError.From(error)));
            },
            TestContext.Current.CancellationToken);

        result.IsSuccess.Should().Be(calls >= succeedAt, "the outcome follows the last attempt");

        return calls;
    }

    /// <summary>
    /// GIVEN a fault that another attempt cannot fix — a missing column, procedure or object, an
    /// invalid statement, or a denied grant
    /// WHEN an idempotent request fails with it
    /// THEN the pipeline MUST run once, because retrying only adds latency and noise to the log.
    /// </summary>
    [Theory]
    [InlineData("DATABASE_COLUMN_MISSING")]
    [InlineData("DATABASE_PROCEDURE_MISSING")]
    [InlineData("DATABASE_OBJECT_MISSING")]
    [InlineData("DATABASE_QUERY_INVALID")]
    [InlineData("DATABASE_PERMISSION_DENIED")]
    public async Task PermanentFault_ShouldNotBeRetried(string code)
    {
        var error = ErrorFor(code);

        var calls = await CallsAsync(new ProbeRequest(), error);

        calls.Should().Be(1, "{0} is a permanent fault", code);
    }

    /// <summary>
    /// GIVEN an infrastructure fault that a second attempt can survive — the server unavailable, a
    /// deadlock victim, a timeout, or the legacy unrecognized failure
    /// WHEN an idempotent request fails with it
    /// THEN the pipeline MUST run three times: the attempt plus two retries.
    /// </summary>
    [Theory]
    [InlineData("DATABASE_UNAVAILABLE")]
    [InlineData("DATABASE_DEADLOCK")]
    [InlineData("DATABASE_TIMEOUT")]
    [InlineData("DATABASE_ERROR")]
    public async Task TransientFault_ShouldBeRetried(string code)
    {
        var error = ErrorFor(code);

        var calls = await CallsAsync(new ProbeRequest(), error);

        calls.Should().Be(3, "{0} is worth another attempt", code);
    }

    /// <summary>
    /// GIVEN a transient fault that clears on the second attempt
    /// WHEN the pipeline retries
    /// THEN the request MUST succeed, so the retry actually rescues the work.
    /// </summary>
    [Fact]
    public async Task TransientFault_ThatClears_ShouldSucceed()
    {
        var calls = await CallsAsync(new ProbeRequest(), CommonErrors.DatabaseUnavailable(), succeedAt: 2);

        calls.Should().Be(2);
    }

    /// <summary>
    /// GIVEN a command that does not opt in to resilience
    /// WHEN it fails with a transient fault
    /// THEN it MUST run once, because retrying a write can duplicate its effect.
    /// </summary>
    [Fact]
    public async Task NonIdempotentRequest_ShouldNeverBeRetried()
    {
        var calls = await CallsAsync(new NonIdempotentRequest(), CommonErrors.DatabaseUnavailable());

        calls.Should().Be(1);
    }

    [Fact]
    public async Task ConfiguredMaxAttempts_ControlsRetries()
    {
        using var provider = CreateProvider(retryMaxAttempts: "2");
        var behavior = new ResilienceBehavior<ProbeRequest, string>(
            NullLogger<ResilienceBehavior<ProbeRequest, string>>.Instance,
            provider);
        var calls = 0;

        var result = await behavior.Handle(
            new ProbeRequest(),
            (_, _) =>
            {
                calls++;
                return ValueTask.FromResult(Result<string, RequestError>.Failure(
                    RequestError.From(CommonErrors.DatabaseUnavailable())));
            },
            TestContext.Current.CancellationToken);

        calls.Should().Be(2);
        result.ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
    }

    [Fact]
    public async Task KeyedRequestPolicy_IsUsedInsteadOfTheDefaultFallback()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Resilience:Mediator:RetryBaseDelay"] = "00:00:00.001"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddMediatorResilience(configuration);
        services.AddResiliencePolicy<ProbeRequest>(new ResilienceOptions
        {
            RetryMaxAttempts = 1,
            RetryBaseDelay = TimeSpan.FromMilliseconds(1)
        });
        using var provider = services.BuildServiceProvider();
        var failing = Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseUnavailable()));

        var keyedCalls = 0;
        var keyedBehavior = new ResilienceBehavior<ProbeRequest, string>(
            NullLogger<ResilienceBehavior<ProbeRequest, string>>.Instance,
            provider);
        var keyedResult = await keyedBehavior.Handle(
            new ProbeRequest(),
            (_, _) =>
            {
                keyedCalls++;
                return ValueTask.FromResult(failing);
            },
            TestContext.Current.CancellationToken);

        var defaultCalls = 0;
        var defaultBehavior = new ResilienceBehavior<OtherProbeRequest, string>(
            NullLogger<ResilienceBehavior<OtherProbeRequest, string>>.Instance,
            provider);
        var defaultResult = await defaultBehavior.Handle(
            new OtherProbeRequest(),
            (_, _) =>
            {
                defaultCalls++;
                return ValueTask.FromResult(failing);
            },
            TestContext.Current.CancellationToken);

        keyedResult.ShouldFail();
        defaultResult.ShouldFail();
        keyedCalls.Should().Be(1);
        defaultCalls.Should().Be(3);
    }


    [Fact]
    public void PublicPolicyAndRegistrationGuardsIdentifyInvalidArguments()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        using var provider = services.BuildServiceProvider();

        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            MediatorResiliencePolicy.Create(null!, configuration, "request")).ParamName);
        Assert.Equal("configuration", Assert.Throws<ArgumentNullException>(() =>
            MediatorResiliencePolicy.Create(provider, null!, "request")).ParamName);
        Assert.Equal("requestName", Assert.Throws<ArgumentNullException>(() =>
            MediatorResiliencePolicy.Create(provider, configuration, null!)).ParamName);
        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            MediatorResilienceServiceCollectionExtensions.AddMediatorResilience(null!, configuration)).ParamName);
        Assert.Equal("configuration", Assert.Throws<ArgumentNullException>(() =>
            services.AddMediatorResilience(null!)).ParamName);
        Assert.Equal("services", Assert.Throws<ArgumentNullException>(() =>
            MediatorResilienceServiceCollectionExtensions.AddMediatorResilience<ProbeRequest>(null!, configuration)).ParamName);
        Assert.Equal("configuration", Assert.Throws<ArgumentNullException>(() =>
            services.AddMediatorResilience<ProbeRequest>(null!)).ParamName);
    }

    [Fact]
    public async Task ConfiguredKeyedAndDefaultPoliciesReportActualRetryScheduleAndExhaustion()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Resilience:Mediator:RetryMaxAttempts"] = "3",
            ["Resilience:Mediator:RetryBaseDelay"] = "00:00:00.001",
            ["Resilience:Mediator:RetryBackoffFactor"] = "3"
        }).Build();
        var keyedConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Resilience:Mediator:RetryMaxAttempts"] = "2",
            ["Resilience:Mediator:RetryBaseDelay"] = "00:00:00.002"
        }).Build();
        var (logger, loggerFactory) = CreateDiagnosticLogger();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(loggerFactory);
        Assert.Same(services, services.AddMediatorResilience(configuration));
        Assert.Same(services, services.AddMediatorResilience<ProbeRequest>(keyedConfiguration));
        using var provider = services.BuildServiceProvider();
        var token = TestContext.Current.CancellationToken;
        var failure = RequestError.From(CommonErrors.DatabaseUnavailable());

        var defaultCalls = 0;
        var defaultBehavior = new ResilienceBehavior<OtherProbeRequest, string>(
            loggerFactory.CreateLogger<ResilienceBehavior<OtherProbeRequest, string>>(), provider);
        var defaultResult = await defaultBehavior.Handle(new(), (_, _) =>
        {
            defaultCalls++;
            return ValueTask.FromResult(Result<string, RequestError>.Failure(failure));
        }, token);
        Assert.Equal(3, defaultCalls);
        Assert.Equal(failure, defaultResult.ShouldFail());

        Assert.Collection(DiagnosticEvents(logger),
            entry => AssertRetry(entry, "default", failure.Error.Code, 1, 3, 1),
            entry => AssertRetry(entry, "default", failure.Error.Code, 2, 3, 3),
            entry => AssertExhausted(entry, nameof(OtherProbeRequest), failure.Error.Code));

        logger.Invocations.Clear();
        var keyedCalls = 0;
        var keyedBehavior = new ResilienceBehavior<ProbeRequest, string>(
            loggerFactory.CreateLogger<ResilienceBehavior<ProbeRequest, string>>(), provider);
        var keyedResult = await keyedBehavior.Handle(new(), (_, _) =>
        {
            keyedCalls++;
            return ValueTask.FromResult(Result<string, RequestError>.Failure(failure));
        }, token);
        Assert.Equal(2, keyedCalls);
        Assert.Equal(failure, keyedResult.ShouldFail());
        Assert.Collection(DiagnosticEvents(logger),
            entry => AssertRetry(entry, nameof(ProbeRequest), failure.Error.Code, 1, 2, 2),
            entry => AssertExhausted(entry, nameof(ProbeRequest), failure.Error.Code));
    }

    [Fact]
    public async Task PermanentNonIdempotentAndSuccessfulRequestsDoNotReportExhaustedRetries()
    {
        var (logger, loggerFactory) = CreateDiagnosticLogger();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Resilience:Mediator:RetryBaseDelay"] = "00:00:00.001"
        }).Build();
        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(loggerFactory);
        services.AddMediatorResilience(configuration);
        using var provider = services.BuildServiceProvider();
        var token = TestContext.Current.CancellationToken;

        async Task Run<TRequest>(TRequest request, Result<string, RequestError> expected) where TRequest : IRequest<string>
        {
            var calls = 0;
            var behavior = new ResilienceBehavior<TRequest, string>(
                loggerFactory.CreateLogger<ResilienceBehavior<TRequest, string>>(), provider);
            var outcome = await behavior.Handle(request, (_, _) =>
            {
                calls++;
                return ValueTask.FromResult(expected);
            }, token);
            Assert.Equal(1, calls);
            Assert.Equal(expected, outcome);
            Assert.Empty(DiagnosticEvents(logger));
        }

        await Run(new ProbeRequest(), Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseProcedureMissing())));
        await Run(new NonIdempotentRequest(), Result<string, RequestError>.Failure(
            RequestError.From(CommonErrors.DatabaseUnavailable())));
        await Run(new ProbeRequest(), Result<string, RequestError>.Success("ok"));
    }

    private static (Mock<ILogger> Logger, ILoggerFactory Factory) CreateDiagnosticLogger()
    {
        var logger = new Mock<ILogger>();
        logger.Setup(x => x.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        var factory = new Mock<ILoggerFactory>();
        factory.Setup(x => x.CreateLogger(It.IsAny<string>())).Returns(logger.Object);
        return (logger, factory.Object);
    }

    private static Moq.IInvocation[] DiagnosticEvents(Mock<ILogger> logger) =>
        logger.Invocations.Where(invocation => invocation.Method.Name == nameof(ILogger.Log)).ToArray();

    private static IReadOnlyDictionary<string, object?> AssertDiagnostic(
        Moq.IInvocation entry, LogLevel expectedLevel, string requestName, string errorCode)
    {
        Assert.Equal(expectedLevel, Assert.IsType<LogLevel>(entry.Arguments[0]));
        var state = Assert.IsAssignableFrom<IReadOnlyList<KeyValuePair<string, object?>>>(entry.Arguments[2]);
        var fields = state.ToDictionary(field => field.Key, field => field.Value);
        Assert.Equal(requestName, Assert.IsType<string>(fields["RequestName"]));
        Assert.Equal(errorCode, Assert.IsType<string>(fields["ErrorCode"]));
        return fields;
    }

    private static void AssertRetry(Moq.IInvocation entry, string requestName, string errorCode,
        int retryCount, int maxAttempts, double delayMilliseconds)
    {
        var fields = AssertDiagnostic(entry, LogLevel.Warning, requestName, errorCode);
        Assert.Equal(retryCount, Assert.IsType<int>(fields["RetryCount"]));
        Assert.Equal(maxAttempts, Assert.IsType<int>(fields["MaxAttempts"]));
        Assert.Equal(delayMilliseconds, Assert.IsType<double>(fields["DelayMilliseconds"]));
        Assert.Contains("transient", entry.Arguments[2]?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertExhausted(Moq.IInvocation entry, string requestName, string errorCode)
    {
        _ = AssertDiagnostic(entry, LogLevel.Error, requestName, errorCode);
        Assert.Contains("exhausted", entry.Arguments[2]?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private static Error ErrorFor(string code) => code switch
    {
        "DATABASE_COLUMN_MISSING" => CommonErrors.DatabaseColumnMissing(),
        "DATABASE_PROCEDURE_MISSING" => CommonErrors.DatabaseProcedureMissing(),
        "DATABASE_OBJECT_MISSING" => CommonErrors.DatabaseObjectMissing(),
        "DATABASE_QUERY_INVALID" => CommonErrors.DatabaseQueryInvalid(),
        "DATABASE_PERMISSION_DENIED" => CommonErrors.DatabasePermissionDenied(),
        "DATABASE_UNAVAILABLE" => CommonErrors.DatabaseUnavailable(),
        "DATABASE_DEADLOCK" => CommonErrors.DatabaseDeadlock(),
        "DATABASE_TIMEOUT" => CommonErrors.DatabaseTimeout(),
        "DATABASE_ERROR" => CommonErrors.DatabaseError(),
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "unknown probe code")
    };
}
