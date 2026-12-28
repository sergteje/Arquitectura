using System.Diagnostics;
using Arquitectura.Host.Web.Middleware;
using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Errors;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Notifications;
using BuildingBlocks.Infrastructure.DependencyInjection;
using FluentAssertions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Modules.Weather.Contracts;
using Modules.Weather.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Mediator;

public sealed class AlertClockCompositionTests
{
    private sealed class CapturingQueue : IFailureAlertQueue
    {
        public List<FailureAlert> Alerts { get; } = [];
        public void Enqueue(FailureAlert alert) => Alerts.Add(alert);
    }

    [Fact]
    public async Task GeneratedMediatorAndRegisteredExceptionHandlerUseTheSameOverriddenClock()
    {
        var token = TestContext.Current.CancellationToken;
        using var defaults = new ServiceCollection()
            .AddBuildingBlocksInfrastructure(new ConfigurationBuilder().Build()).BuildServiceProvider();
        defaults.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(TimeProvider.System);

        var instant = new DateTimeOffset(2040, 2, 29, 23, 59, 59, TimeSpan.Zero).AddTicks(123);
        var clock = new FakeTimeProvider(instant);
        var queue = new CapturingQueue();
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        const string version = "0011223344556677";
        var expectedVersion = Convert.FromHexString(version);
        repository.Setup(x => x.DeleteAsync(17, It.Is<byte[]>(bytes => bytes.SequenceEqual(expectedVersion)), token))
            .ReturnsAsync(Result.Failure(CommonErrors.DatabaseUnavailable()));

        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Documents:Enabled", "false");
            builder.UseSetting("ConnectionStrings:DefaultConnection", " ");
            builder.UseSetting("Jwt:Key", Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            builder.UseSetting("ApiKey:Key", Guid.NewGuid().ToString("N"));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IFailureAlertQueue>();
                services.AddSingleton<IFailureAlertQueue>(queue);
                services.RemoveAll<IWeatherForecastRepository>();
                services.AddSingleton(repository.Object);
                services.RemoveAll<IDistributedCacheService>();
                services.AddSingleton(cache.Object);
            });
        });

        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetServices<TimeProvider>().Should().ContainSingle().Which.Should().BeSameAs(clock);
        var mediator = scope.ServiceProvider.GetRequiredService<ResulTus.Mediator.IMediator>();
        using var trace = new Activity("alert-clock-probe").SetIdFormat(ActivityIdFormat.W3C).Start();
        (await mediator.Send<DeleteWeatherForecastCommand, Result<Unit, RequestError>>(new(17, version), token))
            .ShouldFail().Error.Code.Should().Be("DATABASE_UNAVAILABLE");
        var first = queue.Alerts.Should().ContainSingle().Which;
        first.OccurredAt.Should().Be(instant);
        first.TraceId.Should().Be(trace.TraceId.ToString());

        clock.Advance(TimeSpan.FromSeconds(2));
        var exceptionHandler = scope.ServiceProvider.GetServices<IExceptionHandler>().OfType<GlobalExceptionHandler>().Single();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = "GET";
        context.Request.Path = "/fixture";
        using var body = new MemoryStream();
        context.Response.Body = body;
        (await exceptionHandler.TryHandleAsync(context, new InvalidCastException("fixture"), token)).Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        queue.Alerts.Should().HaveCount(2);
        var second = queue.Alerts[1];
        second.Code.Should().Be("INTERNAL_ERROR");
        second.OccurredAt.Should().Be(instant.AddSeconds(2));
        second.TraceId.Should().Be(trace.TraceId.ToString());

        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        cache.VerifyNoOtherCalls();
    }
}
