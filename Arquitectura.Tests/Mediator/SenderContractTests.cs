using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Infrastructure.DependencyInjection;
using BuildingBlocks.Infrastructure.Mediator;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ResulTus;
using ResulTus.Validation;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class SenderContractTests
{
    private sealed record ReadName : IQuery<string>;

    [Fact]
    public async Task Send_PreservesRequestIdentityTokenAndValue()
    {
        var request = new ReadName();
        var token = TestContext.Current.CancellationToken;
        var mediator = new Mock<ResulTus.Mediator.IMediator>(MockBehavior.Strict);
        mediator.Setup(x => x.Send<Result<string, RequestError>>(
                It.Is<ResulTus.Mediator.IRequest<Result<string, RequestError>>>(value => ReferenceEquals(value, request)), token))
            .Returns(new ValueTask<Result<string, RequestError>>(Result<string, RequestError>.Success("name")));

        var result = await new Sender(mediator.Object).Send(request, token);

        Assert.True(result.TryGetValue(out var value));
        Assert.Equal("name", value);
        mediator.Verify(x => x.Send<Result<string, RequestError>>(request, token), Times.Once);
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_PreservesTypedFailureAndValidationDetails()
    {
        var request = new ReadName();
        var token = TestContext.Current.CancellationToken;
        var errors = new ValidationErrors([new ValidationIssue("Name", "required", "NotEmpty")]);
        var failure = new RequestError(Error.Validation("VALIDATION_ERROR", "invalid payload"), errors);
        var mediator = new Mock<ResulTus.Mediator.IMediator>(MockBehavior.Strict);
        mediator.Setup(x => x.Send<Result<string, RequestError>>(request, token))
            .Returns(new ValueTask<Result<string, RequestError>>(Result<string, RequestError>.Failure(failure)));

        var result = await new Sender(mediator.Object).Send(request, token);

        Assert.True(result.TryGetError(out var error));
        Assert.Same(failure, error);
        Assert.Same(errors, error!.ValidationErrors);
        mediator.Verify(x => x.Send<Result<string, RequestError>>(request, token), Times.Once);
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_NullRequestFailsWithoutDispatch()
    {
        var mediator = new Mock<ResulTus.Mediator.IMediator>(MockBehavior.Strict);
        await Assert.ThrowsAsync<ArgumentNullException>("request", async () =>
        {
            Assert.True((await new Sender(mediator.Object).Send<string>(null!, TestContext.Current.CancellationToken)).IsSuccess);
        });
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Send_PropagatesCallerCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;
        var request = new ReadName();
        var mediator = new Mock<ResulTus.Mediator.IMediator>(MockBehavior.Strict);
        mediator.Setup(x => x.Send<Result<string, RequestError>>(request, token))
            .Returns(ValueTask.FromCanceled<Result<string, RequestError>>(token));

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            Assert.True((await new Sender(mediator.Object).Send(request, token)).IsSuccess);
        });
        Assert.Equal(token, error.CancellationToken);
        mediator.Verify(x => x.Send<Result<string, RequestError>>(request, token), Times.Once);
        mediator.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddMediator_RegistersScopedAdapterOnceAndPreservesOverride()
    {
        var mediator = new Mock<ResulTus.Mediator.IMediator>(MockBehavior.Strict);
        var services = new ServiceCollection();
        services.AddSingleton(mediator.Object);

        Assert.Same(services, services.AddMediator());
        Assert.Same(services, services.AddMediator());
        var registration = Assert.Single(services, descriptor => descriptor.ServiceType == typeof(ISender));
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
        Assert.Equal(typeof(Sender), registration.ImplementationType);
        using var provider = services.BuildServiceProvider();
        using var first = provider.CreateScope();
        using var second = provider.CreateScope();
        var sender = first.ServiceProvider.GetRequiredService<ISender>();
        Assert.IsType<Sender>(sender);
        Assert.Same(sender, first.ServiceProvider.GetRequiredService<ISender>());
        Assert.NotSame(sender, second.ServiceProvider.GetRequiredService<ISender>());

        var custom = new Mock<ISender>(MockBehavior.Strict);
        var overrides = new ServiceCollection();
        overrides.AddSingleton(custom.Object);
        overrides.AddMediator();
        using var overrideProvider = overrides.BuildServiceProvider();
        Assert.Same(custom.Object, overrideProvider.GetRequiredService<ISender>());
        mediator.VerifyNoOtherCalls();
    }
}
