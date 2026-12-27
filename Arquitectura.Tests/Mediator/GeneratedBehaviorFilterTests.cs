using System.Reflection;
using System.Security.Cryptography;
using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.Infrastructure.Behaviors;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Modules.LabRequests.Contracts;
using Modules.Weather.Contracts;
using Modules.Weather.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class GeneratedBehaviorFilterTests
{
    [Fact]
    public void GeneratedRegistrationClosesOnlyMarkerRequestsInOriginalPipelineOrder()
    {
        // This is the real Host-generated extension, not test-created behavior registrations.
        var services = new ServiceCollection();
        services.AddResulTusMediator();

        var selected = services.Where(descriptor =>
            descriptor.ServiceType.IsGenericType &&
            (descriptor.ServiceType.GetGenericTypeDefinition() == typeof(ResilienceBehavior<,>) ||
             descriptor.ServiceType.GetGenericTypeDefinition() == typeof(CacheInvalidationBehavior<,>))).ToArray();

        selected.Select(descriptor => descriptor.ServiceType).Should().BeEquivalentTo(new[]
        {
            typeof(ResilienceBehavior<GetWeatherForecastQuery, PaginatedResponse<WeatherForecastDto>>),
            typeof(ResilienceBehavior<GetWeatherForecastByIdQuery, WeatherForecastDto>),
            typeof(CacheInvalidationBehavior<CreateWeatherForecastCommand, WeatherForecastDto>),
            typeof(CacheInvalidationBehavior<UpdateWeatherForecastCommand, WeatherForecastDto>),
            typeof(CacheInvalidationBehavior<DeleteWeatherForecastCommand, Unit>)
        });
        selected.Should().OnlyContain(descriptor => descriptor.Lifetime == ServiceLifetime.Scoped
            && descriptor.ImplementationType == descriptor.ServiceType);

        AssertOrder<GetWeatherForecastQuery, PaginatedResponse<WeatherForecastDto>>(services, typeof(ResilienceBehavior<,>));
        AssertOrder<GetWeatherForecastByIdQuery, WeatherForecastDto>(services, typeof(ResilienceBehavior<,>));
        AssertOrder<CreateWeatherForecastCommand, WeatherForecastDto>(services, typeof(CacheInvalidationBehavior<,>));
        AssertOrder<UpdateWeatherForecastCommand, WeatherForecastDto>(services, typeof(CacheInvalidationBehavior<,>));
        AssertOrder<DeleteWeatherForecastCommand, Unit>(services, typeof(CacheInvalidationBehavior<,>));
        AssertOrder<ListLabRequestsQuery, LabRequestPage>(services);

        typeof(ResilienceBehavior<,>).GetCustomAttribute<ResulTus.Mediator.PipelineBehaviorAttribute>()!.Order.Should().Be(30);
        typeof(CacheInvalidationBehavior<,>).GetCustomAttribute<ResulTus.Mediator.PipelineBehaviorAttribute>()!.Order.Should().Be(40);
    }

    private static void AssertOrder<TRequest, TResponse>(IServiceCollection services, Type? selected = null)
        where TRequest : IRequest<TResponse>
    {
        var relevant = new[]
        {
            typeof(DiagnosticsBehavior<,>), typeof(LoggingBehavior<,>),
            typeof(ResilienceBehavior<,>), typeof(CacheInvalidationBehavior<,>)
        };
        Type[] expected = selected is null ? [typeof(DiagnosticsBehavior<,>), typeof(LoggingBehavior<,>)]
            : [typeof(DiagnosticsBehavior<,>), typeof(LoggingBehavior<,>), selected];
        // The generator emits the closed dependency registrations in its pipeline order.
        services.Select(descriptor => descriptor.ServiceType)
            .Where(type => type.IsConstructedGenericType && relevant.Contains(type.GetGenericTypeDefinition())
                && type.GetGenericArguments()[0] == typeof(TRequest)
                && type.GetGenericArguments()[1] == typeof(TResponse))
            .Select(type => type.GetGenericTypeDefinition()).Should().Equal(expected);
    }

    [Fact]
    public async Task GeneratedDispatchRetriesWeatherReadButNeverWriteAndInvalidatesOnlyAfterCommit()
    {
        var token = TestContext.Current.CancellationToken;
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(token);
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        const string version = "0011223344556677";
        var expectedVersion = Convert.FromHexString(version);
        var forecast = new WeatherForecastDto { Id = 17, Summary = "test", Version = version };
        cache.Setup(x => x.GetGenerationAsync(WeatherCacheKeys.Prefix, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);
        repository.SetupSequence(x => x.GetByIdAsync(17, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(CommonErrors.DatabaseUnavailable()))
            .ReturnsAsync(Result<WeatherForecastDto>.Success(forecast));
        repository.Setup(x => x.DeleteAsync(18, It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), token))
            .ReturnsAsync(Result.Failure(CommonErrors.DatabaseUnavailable()));
        repository.Setup(x => x.DeleteAsync(17, It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), caller.Token)).Returns(() =>
        {
            caller.Cancel(); // Simulate cancellation immediately after the successful write.
            return Task.FromResult(Result.Success());
        });
        cache.Setup(x => x.InvalidateGenerationAsync(WeatherCacheKeys.Prefix, CancellationToken.None))
            .ReturnsAsync(true);

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production"); // In-process test host, no real database or deployment.
            builder.UseSetting("Documents:Enabled", "false");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.UseSetting("Resilience:Mediator:RetryBaseDelay", "00:00:00.001");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IWeatherForecastRepository>();
                services.AddSingleton(repository.Object);
                services.RemoveAll<IDistributedCacheService>();
                services.AddSingleton(cache.Object);
            });
        });
        using var scope = factory.Services.CreateScope();
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();

        (await mediator.Send<GetWeatherForecastByIdQuery, Result<WeatherForecastDto, RequestError>>(new(17, Fresh: false), token))
            .ShouldSucceed().Should().BeSameAs(forecast);
        repository.Verify(x => x.GetByIdAsync(17, It.IsAny<CancellationToken>()), Times.Exactly(2));
        cache.Verify(x => x.GetGenerationAsync(WeatherCacheKeys.Prefix, It.IsAny<CancellationToken>()), Times.Exactly(2));
        cache.Verify(x => x.InvalidateGenerationAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        (await mediator.Send<DeleteWeatherForecastCommand, Result<Unit, RequestError>>(new(18, version), token))
            .ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
        repository.Verify(x => x.DeleteAsync(18, It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), token), Times.Once);
        cache.Verify(x => x.InvalidateGenerationAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        (await mediator.Send<DeleteWeatherForecastCommand, Result<Unit, RequestError>>(new(17, version), caller.Token)).ShouldSucceed();
        caller.IsCancellationRequested.Should().BeTrue();
        repository.Verify(x => x.DeleteAsync(17, It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), caller.Token), Times.Once);
        cache.Verify(x => x.InvalidateGenerationAsync(WeatherCacheKeys.Prefix, CancellationToken.None), Times.Once);
        repository.VerifyNoOtherCalls();
        cache.VerifyNoOtherCalls();
    }
}
