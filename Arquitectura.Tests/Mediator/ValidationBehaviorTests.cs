using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modules.Auth.Contracts;
using ResulTus;
using ResulTus.Contracts;
using ResulTus.Contracts.Mediator;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public class ValidationBehaviorTests
{
    private sealed record SampleRequest(string Name) : IRequest<string>;

    private sealed class SampleValidator : ContractValidator<SampleRequest>
    {
        public SampleValidator() => RuleFor(request => request.Name).NotEmpty();
    }

    private sealed class AsyncValidator : IContractAsyncValidator<SampleRequest>
    {
        public ValueTask<Result<SampleRequest, ResulTus.Validation.ValidationErrors>> ValidateAsync(
            SampleRequest instance,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(Result<SampleRequest, ResulTus.Validation.ValidationErrors>.Failure(
                new ResulTus.Validation.ValidationErrors(
                    [new ResulTus.Validation.ValidationIssue("Name", "Name rejected asynchronously", "REQ")])));
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                messages.Add(formatter(state, exception));
        }
    }

    private static ServiceProvider Provider(
        Action<IServiceCollection>? configure = null,
        CapturingLoggerProvider? loggerProvider = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(builder =>
        {
            if (loggerProvider is not null)
            {
                builder.AddProvider(loggerProvider);
            }
        });
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static ContractValidationBehavior<SampleRequest, Result<string, RequestError>> Behavior(
        IServiceProvider provider) =>
        new(provider);

    [Fact]
    public async Task Handle_WhenARuleFails_ReturnsValidationFailureWithoutCallingNext()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var provider = Provider(
            services => services.AddContractRequestValidation<SampleRequest, string>(new SampleValidator()),
            loggerProvider);
        var behavior = Behavior(provider);
        var nextCalled = false;

        var result = await behavior.Handle(
            new SampleRequest(string.Empty),
            (request, _) =>
            {
                nextCalled = true;
                return ValueTask.FromResult(Result<string, RequestError>.Success("ok"));
            },
            TestContext.Current.CancellationToken);

        var requestError = result.ShouldFail();
        requestError.Error.Type.Should().Be(ErrorType.Validation);
        requestError.Error.Code.Should().Be("VALIDATION_ERROR");
        requestError.ValidationErrors.Should().NotBeNull();
        requestError.ValidationErrors!.Issues.Should().NotBeEmpty();
        requestError.ValidationErrors.Issues[0].Field.Should().Contain("Name");
        nextCalled.Should().BeFalse();
        loggerProvider.Messages.Should().ContainSingle(message =>
            message.Contains("SampleRequest", StringComparison.Ordinal)
            && message.Contains("Name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Handle_WhenRulesPass_ContinuesThePipeline()
    {
        await using var provider = Provider(
            services => services.AddContractRequestValidation<SampleRequest, string>(new SampleValidator()));

        var result = await Behavior(provider).Handle(
            new SampleRequest("Ada"),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed().Should().Be("ok");
    }

    [Fact]
    public async Task Handle_WithMultipleRules_AggregatesIssuesInOrder()
    {
        await using var combined = Provider(
            services => services.AddContractRequestValidation<SampleRequest, string>(new MinAndMaxValidator()));
        var nextCalled = false;

        var result = await Behavior(combined).Handle(
            new SampleRequest("Ada Lovelace"),
            (_, _) =>
            {
                nextCalled = true;
                return ValueTask.FromResult(Result<string, RequestError>.Success("ok"));
            },
            TestContext.Current.CancellationToken);

        var requestError = result.ShouldFail();
        requestError.Error.Code.Should().Be("VALIDATION_ERROR");
        requestError.ValidationErrors!.Issues.Should().HaveCount(2);
        requestError.ValidationErrors.Issues.Should().OnlyContain(issue => issue.Field.Contains("Name"));
        nextCalled.Should().BeFalse();
    }

    private sealed class MinAndMaxValidator : ContractValidator<SampleRequest>
    {
        public MinAndMaxValidator()
        {
            RuleFor(request => request.Name).MaximumLength(2).WithMessage("Name is too long");
            RuleFor(request => request.Name).MinimumLength(50).WithMessage("Name is too short");
        }
    }

    [Fact]
    public async Task Handle_WithAsyncValidator_ReturnsValidationFailure()
    {
        await using var provider = Provider(
            services => services.AddContractAsyncRequestValidation<SampleRequest, string>(new AsyncValidator()));
        var nextCalled = false;

        var result = await Behavior(provider).Handle(
            new SampleRequest("Ada"),
            (_, _) =>
            {
                nextCalled = true;
                return ValueTask.FromResult(Result<string, RequestError>.Success("ok"));
            },
            TestContext.Current.CancellationToken);

        result.ShouldFail().ValidationErrors!.Issues.Should().ContainSingle(issue =>
            issue.Field.Contains("Name") && issue.Message == "Name rejected asynchronously");
        nextCalled.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_WithNoValidator_ContinuesThePipeline()
    {
        await using var provider = Provider();

        var result = await Behavior(provider).Handle(
            new SampleRequest(string.Empty),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed().Should().Be("ok");
    }

    [Fact]
    public async Task GeneratedMediator_DispatchesInvalidRequestThroughContractValidation()
    {
        using var factory = new WebApplicationFactory<global::Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
                builder.UseSetting("ASPNETCORE_ENVIRONMENT", "Development");
                builder.UseSetting("Jwt:Key", "contract-dispatch-test-signing-key-0123456789");
            });
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<BuildingBlocks.Abstractions.Mediator.ISender>();

        var result = await sender.Send(
            new LoginCommand(new LoginRequest("bad", string.Empty)),
            TestContext.Current.CancellationToken);

        var requestError = result.ShouldFail();
        requestError.Error.Code.Should().Be("VALIDATION_ERROR");
        requestError.ValidationErrors.Should().NotBeNull();
        requestError.ValidationErrors!.Issues.Select(issue => issue.Field)
            .Should().Equal("Request.Email", "Request.Password");
    }

    [Fact]
    public void ValidatorTests_UseResulTusTestingAssertions()
    {
        var validation = new SampleValidator().TestValidate(new SampleRequest(string.Empty));

        validation.ShouldHaveValidationErrorFor(x => x.Name)
            .WithMessage("'Name' must not be empty.")
            .WithErrorCode("Contract.NotEmpty");
    }
}
