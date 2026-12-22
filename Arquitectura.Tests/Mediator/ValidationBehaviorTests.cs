using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.Behaviors;
using FluentAssertions;
using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public class ValidationBehaviorTests
{
    private sealed record SampleRequest(string Name) : IRequest<string>;

    private sealed class SampleValidator : AbstractValidator<SampleRequest>
    {
        public SampleValidator() => RuleFor(request => request.Name).NotEmpty();
    }

    private static ValidationBehavior<SampleRequest, string> Behavior(
        params IValidator<SampleRequest>[] validators) =>
        new(validators, NullLogger<ValidationBehavior<SampleRequest, string>>.Instance);

    [Fact]
    public async Task Handle_WhenARuleFails_ReturnsValidationFailureWithoutCallingNext()
    {
        var behavior = Behavior(new SampleValidator());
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
    }

    [Fact]
    public async Task Handle_WhenRulesPass_ContinuesThePipeline()
    {
        var behavior = Behavior(new SampleValidator());

        var result = await behavior.Handle(
            new SampleRequest("Ada"),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed().Should().Be("ok");
    }

    [Fact]
    public async Task Handle_WithNoValidator_ContinuesThePipeline()
    {
        var behavior = Behavior();

        var result = await behavior.Handle(
            new SampleRequest(string.Empty),
            (_, _) => ValueTask.FromResult(Result<string, RequestError>.Success("ok")),
            TestContext.Current.CancellationToken);

        result.ShouldSucceed().Should().Be("ok");
    }
}
