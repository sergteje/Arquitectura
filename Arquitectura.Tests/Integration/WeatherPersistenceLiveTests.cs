using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Modules.Auth.Contracts;
using Modules.Weather.Contracts;
using Xunit;

namespace Arquitectura.Tests.Integration;

/// <summary>Exercises the Weather API against the SQL procedures deployed by Integration CI.</summary>
public sealed class WeatherPersistenceLiveTests
{
    public static bool Enabled => Environment.GetEnvironmentVariable("RUN_LIVE_INTEGRATION") == "1";

    [Fact]
    public void PaginationOffset_UsesWideArithmetic()
    {
        new PaginationRequest { Page = int.MaxValue, PageSize = 100 }.Skip.Should().Be(214748364600L);
        new PaginationRequest { Page = 2, PageSize = 20 }.Skip.Should().Be(20L);
    }

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task WeatherCrudAndExtremeOffset_UseActualPersistence()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var client = factory.CreateClient();
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"weather-live-{Guid.NewGuid():N}@example.invalid",
                Guid.NewGuid().ToString("N") + "Aa1!", "Integration", "Fixture"), token);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = await registration.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        const string path = "/api/weatherforecast";
        var request = new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            TemperatureC = 15,
            Summary = $"Weather integration {Guid.NewGuid():N}"
        };
        using var created = await client.PostAsJsonAsync(path, request, token);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var forecast = await created.Content.ReadFromJsonAsync<WeatherForecastDto>(token);
        Assert.NotNull(forecast);
        var itemPath = $"{path}/{forecast.Id}";
        try
        {
            request.TemperatureC = 25;
            using var updated = await client.PutAsJsonAsync(itemPath, request, token);
            updated.StatusCode.Should().Be(HttpStatusCode.OK);
            var update = await updated.Content.ReadFromJsonAsync<WeatherForecastDto>(token);
            Assert.NotNull(update);
            update.TemperatureC.Should().Be(25);
            var persisted = await client.GetFromJsonAsync<WeatherForecastDto>(itemPath, token);
            Assert.NotNull(persisted);
            persisted.TemperatureC.Should().Be(25);

            var ordinary = await client.GetFromJsonAsync<PaginatedResponse<WeatherForecastDto>>(
                $"{path}?page=1&pageSize=100", token);
            Assert.NotNull(ordinary);
            ordinary.Items.Should().Contain(item => item.Id == forecast.Id);
            var extreme = await client.GetFromJsonAsync<PaginatedResponse<WeatherForecastDto>>(
                $"{path}?page={int.MaxValue}&pageSize=100", token);
            Assert.NotNull(extreme);
            extreme.Page.Should().Be(int.MaxValue);
            extreme.Items.Should().BeEmpty();
            extreme.TotalCount.Should().BeGreaterThan(0);

            using var deleted = await client.DeleteAsync(itemPath, token);
            deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
            using var missingPut = await client.PutAsJsonAsync(itemPath, request, token);
            missingPut.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await missingPut.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_NOT_FOUND");
            using var missingDelete = await client.DeleteAsync(itemPath, token);
            missingDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await missingDelete.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_NOT_FOUND");
        }
        finally
        {
            using var cleanup = await client.DeleteAsync(itemPath, CancellationToken.None);
        }
    }
}
