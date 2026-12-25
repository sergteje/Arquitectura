using BuildingBlocks.Abstractions.Caching;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Modules.Weather.Contracts;
using Modules.Weather.Errors;
using Modules.Weather.Features.Weather.Handlers;
using Modules.Weather.Persistence;
using Moq;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public sealed class WeatherForecastHandlerTests
{
    private static CreateWeatherForecastRequest Forecast() => new()
    {
        Date = new DateOnly(2026, 12, 26),
        TemperatureC = 15,
        Summary = "Mild"
    };

    [Fact]
    public async Task Create_LeavesIdentityForRepositoryAndReturnsPersistedForecast()
    {
        var token = TestContext.Current.CancellationToken;
        var request = Forecast();
        var persisted = new WeatherForecastDto
        {
            Id = 42, Date = request.Date, TemperatureC = request.TemperatureC, Summary = request.Summary
        };
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.CreateAsync(It.Is<WeatherForecastDto>(dto =>
                dto.Id == 0 && dto.Date == request.Date && dto.TemperatureC == request.TemperatureC && dto.Summary == request.Summary), token))
            .ReturnsAsync(Result<WeatherForecastDto>.Success(persisted));

        var result = await new CreateWeatherForecastCommandHandler(repository.Object)
            .Handle(new CreateWeatherForecastCommand(request), token);

        result.ShouldSucceed().Should().BeSameAs(persisted);
        repository.VerifyAll();
    }

    [Fact]
    public async Task Update_MissingForecast_PropagatesNotFoundAndUsesRouteIdentity()
    {
        var token = TestContext.Current.CancellationToken;
        var request = Forecast();
        const int id = 42;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.UpdateAsync(id, It.Is<WeatherForecastDto>(dto =>
                dto.Id == id && dto.Date == request.Date && dto.TemperatureC == request.TemperatureC && dto.Summary == request.Summary), token))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastNotFound(id)));

        var result = await new UpdateWeatherForecastCommandHandler(repository.Object)
            .Handle(new UpdateWeatherForecastCommand(id, request), token);

        var error = result.ShouldFail().Error;
        error.Type.Should().Be(ErrorType.NotFound);
        error.Code.Should().Be("WEATHERFORECAST_NOT_FOUND");
        repository.VerifyAll();
    }

    [Fact]
    public async Task Delete_MissingForecast_PropagatesNotFound()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.DeleteAsync(id, token))
            .ReturnsAsync(Result.Failure(WeatherErrors.ForecastNotFound(id)));

        var result = await new DeleteWeatherForecastCommandHandler(repository.Object)
            .Handle(new DeleteWeatherForecastCommand(id), token);

        var error = result.ShouldFail().Error;
        error.Type.Should().Be(ErrorType.NotFound);
        error.Code.Should().Be("WEATHERFORECAST_NOT_FOUND");
        repository.VerifyAll();
    }

    [Fact]
    public async Task ById_CacheMiss_DoesNotCacheNotFound()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetByIdAsync(id, token))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastNotFound(id)));
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.GetGenerationAsync("weatherforecast", token)).ReturnsAsync("generation");
        cache.Setup(x => x.GetAsync<WeatherForecastDto>("query:v2:weatherforecast:generation:weatherforecast:42", token))
            .ReturnsAsync((WeatherForecastDto?)null);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastByIdQuery(id), token);

        result.ShouldFail().Error.Type.Should().Be(ErrorType.NotFound);
        repository.VerifyAll();
        cache.VerifyAll();
        cache.Verify(x => x.SetAsync(It.IsAny<string>(), It.IsAny<WeatherForecastDto>(), It.IsAny<TimeSpan?>(), token), Times.Never);
    }

    [Fact]
    public async Task ById_GenerationUnavailable_FallsBackToRepositoryWithoutCaching()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var forecast = new WeatherForecastDto { Id = id, Date = new DateOnly(2026, 12, 26), TemperatureC = 15, Summary = "Mild" };
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetByIdAsync(id, token)).ReturnsAsync(Result<WeatherForecastDto>.Success(forecast));
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.GetGenerationAsync("weatherforecast", token)).ReturnsAsync((string?)null);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastByIdQuery(id), token);

        result.ShouldSucceed().Should().BeSameAs(forecast);
        repository.VerifyAll();
        cache.VerifyAll();
        // A failed generation lookup must bypass both cache reads and stores, not fail the valid database read.
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Page_CacheHit_ReturnsMatchingPageWithoutRepositoryCall()
    {
        var token = TestContext.Current.CancellationToken;
        var pagination = new PaginationRequest { Page = 2, PageSize = 20 };
        var page = PaginatedResponse<WeatherForecastDto>.Create([], 2, 20, 20);
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.GetGenerationAsync("weatherforecast", token)).ReturnsAsync("generation");
        cache.Setup(x => x.GetAsync<PaginatedResponse<WeatherForecastDto>>(
                "query:v2:weatherforecast:generation:weatherforecast:all:2:20", token))
            .ReturnsAsync(page);

        var result = await new GetWeatherForecastQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastQuery(pagination), token);

        result.ShouldSucceed().Should().BeSameAs(page);
        cache.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
