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
    private const string Version = "0011223344556677";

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
                dto.Id == id && dto.Date == request.Date && dto.TemperatureC == request.TemperatureC && dto.Summary == request.Summary), It.Is<byte[]>(bytes => bytes.SequenceEqual(Convert.FromHexString(Version))), token))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastNotFound(id)));

        var result = await new UpdateWeatherForecastCommandHandler(repository.Object)
            .Handle(new UpdateWeatherForecastCommand(id, request, Version), token);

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
        repository.Setup(x => x.DeleteAsync(id, It.Is<byte[]>(bytes => bytes.SequenceEqual(Convert.FromHexString(Version))), token))
            .ReturnsAsync(Result.Failure(WeatherErrors.ForecastNotFound(id)));

        var result = await new DeleteWeatherForecastCommandHandler(repository.Object)
            .Handle(new DeleteWeatherForecastCommand(id, Version), token);

        var error = result.ShouldFail().Error;
        error.Type.Should().Be(ErrorType.NotFound);
        error.Code.Should().Be("WEATHERFORECAST_NOT_FOUND");
        repository.VerifyAll();
    }

    [Fact]
    public async Task UpdateAndDelete_ConflictPreservesDomainError()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.UpdateAsync(id, It.IsAny<WeatherForecastDto>(), It.IsAny<byte[]>(), token))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastConflict(id)));
        repository.Setup(x => x.DeleteAsync(id, It.IsAny<byte[]>(), token))
            .ReturnsAsync(Result.Failure(WeatherErrors.ForecastConflict(id)));

        var updated = await new UpdateWeatherForecastCommandHandler(repository.Object)
            .Handle(new UpdateWeatherForecastCommand(id, Forecast(), Version), token);
        var deleted = await new DeleteWeatherForecastCommandHandler(repository.Object)
            .Handle(new DeleteWeatherForecastCommand(id, Version), token);

        updated.ShouldFail().Error.Code.Should().Be("WEATHERFORECAST_CONFLICT");
        deleted.ShouldFail().Error.Type.Should().Be(ErrorType.Conflict);
        repository.VerifyAll();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")]
    [InlineData("001122334455667Z")]
    public async Task InvalidVersionDoesNotReachRepository(string? invalid)
    {
        var token = TestContext.Current.CancellationToken;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        var updated = await new UpdateWeatherForecastCommandHandler(repository.Object)
            .Handle(new UpdateWeatherForecastCommand(42, Forecast(), invalid), token);
        var deleted = await new DeleteWeatherForecastCommandHandler(repository.Object)
            .Handle(new DeleteWeatherForecastCommand(42, invalid), token);
        updated.ShouldFail().Error.Code.Should().Be("WEATHERFORECAST_INVALID_VERSION");
        deleted.ShouldFail().Error.Code.Should().Be("WEATHERFORECAST_INVALID_VERSION");
        repository.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public async Task ById_DefaultAndExplicitRefreshBypassCache(bool? fresh)
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var forecast = new WeatherForecastDto { Id = id, Version = Version };
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetByIdAsync(id, token)).ReturnsAsync(Result<WeatherForecastDto>.Success(forecast));
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(fresh.HasValue ? new GetWeatherForecastByIdQuery(id, fresh.Value) : new GetWeatherForecastByIdQuery(id), token);

        result.ShouldSucceed().Should().BeSameAs(forecast);
        repository.VerifyAll();
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ById_DefaultMissingBypassesCacheAndPreservesNotFound()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetByIdAsync(id, token))
            .ReturnsAsync(Result<WeatherForecastDto>.Failure(WeatherErrors.ForecastNotFound(id)));
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastByIdQuery(id), token);

        result.ShouldFail().Error.Code.Should().Be("WEATHERFORECAST_NOT_FOUND");
        repository.VerifyAll();
        cache.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ById_ExplicitCacheOptIn_ReturnsCachedPayloadWithoutRepository()
    {
        var token = TestContext.Current.CancellationToken;
        const int id = 42;
        var forecast = new WeatherForecastDto { Id = id, Version = Version };
        var repository = new Mock<IWeatherForecastRepository>(MockBehavior.Strict);
        var cache = new Mock<IDistributedCacheService>(MockBehavior.Strict);
        cache.Setup(x => x.GetGenerationAsync("weatherforecast", token)).ReturnsAsync("generation");
        cache.Setup(x => x.GetAsync<WeatherForecastDto>("query:v2:weatherforecast:generation:weatherforecast:rv1:42", token))
            .ReturnsAsync(forecast);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastByIdQuery(id, Fresh: false), token);

        result.ShouldSucceed().Should().BeSameAs(forecast);
        cache.VerifyAll();
        repository.VerifyNoOtherCalls();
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
        cache.Setup(x => x.GetAsync<WeatherForecastDto>("query:v2:weatherforecast:generation:weatherforecast:rv1:42", token))
            .ReturnsAsync((WeatherForecastDto?)null);

        var result = await new GetWeatherForecastByIdQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastByIdQuery(id, Fresh: false), token);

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
            .Handle(new GetWeatherForecastByIdQuery(id, Fresh: false), token);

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
                "query:v2:weatherforecast:generation:weatherforecast:rv1:all:2:20", token))
            .ReturnsAsync(page);

        var result = await new GetWeatherForecastQueryHandler(repository.Object, cache.Object)
            .Handle(new GetWeatherForecastQuery(pagination), token);

        result.ShouldSucceed().Should().BeSameAs(page);
        cache.VerifyAll();
        repository.VerifyNoOtherCalls();
    }
}
