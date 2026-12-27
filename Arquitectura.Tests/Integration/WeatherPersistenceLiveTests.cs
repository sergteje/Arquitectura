using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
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

    private static async Task AuthenticateAsync(HttpClient client, CancellationToken token)
    {
        using var registration = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"weather-live-{Guid.NewGuid():N}@example.invalid",
                Guid.NewGuid().ToString("N") + "Aa1!", "Integration", "Fixture"), token);
        registration.StatusCode.Should().Be(HttpStatusCode.Created);
        var auth = await registration.Content.ReadFromJsonAsync<AuthResponse>(token);
        Assert.NotNull(auth);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
    }

    private static UpdateWeatherForecastRequest Update(WeatherForecastDto forecast, int temperature, string? version) => new()
    {
        Date = forecast.Date,
        Summary = forecast.Summary,
        TemperatureC = temperature,
        ExpectedVersion = version
    };

    private static string DeletePath(string itemPath, string version) => $"{itemPath}?expectedVersion={version}";

    [Fact(Skip = "Requires disposable SQL and Redis services.", SkipUnless = nameof(Enabled))]
    [Trait("Category", "LiveIntegration")]
    public async Task WeatherCrudAndExtremeOffset_UseActualPersistence()
    {
        var token = TestContext.Current.CancellationToken;
        using var root = new WebApplicationFactory<global::Program>();
        using var factory = root.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
        using var first = factory.CreateClient();
        using var second = factory.CreateClient();
        await AuthenticateAsync(first, token);
        await AuthenticateAsync(second, token);

        const string path = "/api/weatherforecast";
        var request = new CreateWeatherForecastRequest
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            TemperatureC = 15,
            Summary = $"Weather integration {Guid.NewGuid():N}"
        };
        using var created = await first.PostAsJsonAsync(path, request, token);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var forecast = await created.Content.ReadFromJsonAsync<WeatherForecastDto>(token);
        Assert.NotNull(forecast);
        forecast.Version.Should().MatchRegex("^[0-9A-F]{16}$");
        var itemPath = $"{path}/{forecast.Id}";
        try
        {
            var read = await second.GetFromJsonAsync<WeatherForecastDto>(itemPath, token);
            Assert.NotNull(read);
            read.Version.Should().Be(forecast.Version);

            // Two independent authenticated clients write the same version. SQL must serialize
            // the compare-and-swap, returning a fresh version to exactly one writer.
            var writes = await Task.WhenAll(
                first.PutAsJsonAsync(itemPath, Update(forecast, 25, forecast.Version), token),
                second.PutAsJsonAsync(itemPath, Update(read, 35, read.Version), token));
            using var writeA = writes[0];
            using var writeB = writes[1];
            writes.Select(response => response.StatusCode).Should().BeEquivalentTo(
                new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
            var winning = writes.Single(response => response.StatusCode == HttpStatusCode.OK);
            var losing = writes.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            (await losing.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_CONFLICT");
            var update = await winning.Content.ReadFromJsonAsync<WeatherForecastDto>(token);
            Assert.NotNull(update);
            update.TemperatureC.Should().Be(writeA.StatusCode == HttpStatusCode.OK ? 25 : 35);
            update.Version.Should().MatchRegex("^[0-9A-F]{16}$").And.NotBe(forecast.Version);

            using var stalePut = await first.PutAsJsonAsync(itemPath, Update(forecast, 99, forecast.Version), token);
            stalePut.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var staleDelete = await second.DeleteAsync(DeletePath(itemPath, forecast.Version), token);
            staleDelete.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await staleDelete.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_CONFLICT");

            foreach (var malformed in new string?[] { null, "", "1234", "001122334455667G" })
            {
                using var malformedPut = await first.PutAsJsonAsync(itemPath, Update(update, 99, malformed), token);
                malformedPut.StatusCode.Should().Be(HttpStatusCode.BadRequest);
                using var malformedDelete = await second.DeleteAsync(
                    malformed is null ? itemPath : DeletePath(itemPath, malformed), token);
                malformedDelete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            }

            var defaultRead = await second.GetFromJsonAsync<WeatherForecastDto>(itemPath, token);
            Assert.NotNull(defaultRead);
            defaultRead.Version.Should().Be(update.Version);
            defaultRead.TemperatureC.Should().Be(update.TemperatureC);
            var persisted = await first.GetFromJsonAsync<WeatherForecastDto>($"{itemPath}?fresh=true", token);
            Assert.NotNull(persisted);
            persisted.Version.Should().Be(update.Version);
            persisted.TemperatureC.Should().Be(update.TemperatureC);

            // Ordinary and drill-down grid rows carry opaque metadata from the same SQL projection.
            using var gridResponse = await first.PostAsJsonAsync("/api/datatable/WeatherForecasts/data",
                new { page = 1, pageSize = 20, search = request.Summary }, token);
            gridResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var grid = await gridResponse.Content.ReadFromJsonAsync<JsonElement>(token);
            var row = grid.GetProperty("items").EnumerateArray().Single();
            row.GetProperty("Id").GetInt32().Should().Be(forecast.Id);
            row.GetProperty("__version").GetString().Should().Be(update.Version);

            using var groupedResponse = await first.PostAsJsonAsync("/api/datatable/WeatherForecasts/data",
                new { page = 1, pageSize = 20, search = request.Summary, groupBy = new[] { "Summary" } }, token);
            groupedResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var grouped = await groupedResponse.Content.ReadFromJsonAsync<JsonElement>(token);
            var group = grouped.GetProperty("items").EnumerateArray().Single();
            group.TryGetProperty("__version", out _).Should().BeFalse();
            using var leafResponse = await first.PostAsJsonAsync("/api/datatable/WeatherForecasts/data",
                new { page = 1, pageSize = 20, groupPath = new[] { new { id = "Summary", value = request.Summary } } }, token);
            leafResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            var leaf = await leafResponse.Content.ReadFromJsonAsync<JsonElement>(token);
            leaf.GetProperty("items").EnumerateArray().Single().GetProperty("__version").GetString().Should().Be(update.Version);

            var ordinary = await first.GetFromJsonAsync<PaginatedResponse<WeatherForecastDto>>(
                $"{path}?page=1&pageSize=100", token);
            Assert.NotNull(ordinary);
            ordinary.Items.Should().Contain(item => item.Id == forecast.Id && item.Version == update.Version);
            var extreme = await first.GetFromJsonAsync<PaginatedResponse<WeatherForecastDto>>(
                $"{path}?page={int.MaxValue}&pageSize=100", token);
            Assert.NotNull(extreme);
            extreme.Page.Should().Be(int.MaxValue);
            extreme.Items.Should().BeEmpty();
            extreme.TotalCount.Should().BeGreaterThan(0);

            // A newly read version allows a subsequent write, including lowercase input.
            using var retry = await second.PutAsJsonAsync(itemPath, Update(persisted, 17, persisted.Version.ToLowerInvariant()), token);
            retry.StatusCode.Should().Be(HttpStatusCode.OK);
            var renewed = await retry.Content.ReadFromJsonAsync<WeatherForecastDto>(token);
            Assert.NotNull(renewed);
            renewed.Version.Should().MatchRegex("^[0-9A-F]{16}$").And.NotBe(persisted.Version);
            using var deleted = await first.DeleteAsync(DeletePath(itemPath, renewed.Version), token);
            deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
            foreach (var suffix in new[] { "", "?fresh=true", "?fresh=false" })
            {
                using var missingRead = await second.GetAsync(itemPath + suffix, token);
                missingRead.StatusCode.Should().Be(HttpStatusCode.NotFound);
                (await missingRead.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_NOT_FOUND");
            }
            using var missingPut = await first.PutAsJsonAsync(itemPath, Update(renewed, 20, renewed.Version), token);
            missingPut.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await missingPut.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_NOT_FOUND");
            using var missingDelete = await second.DeleteAsync(DeletePath(itemPath, renewed.Version), token);
            missingDelete.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await missingDelete.Content.ReadAsStringAsync(token)).Should().Contain("WEATHERFORECAST_NOT_FOUND");
        }
        finally
        {
            using var cleanupRead = await first.GetAsync(itemPath, CancellationToken.None);
            if (cleanupRead.IsSuccessStatusCode)
            {
                var current = await cleanupRead.Content.ReadFromJsonAsync<WeatherForecastDto>(CancellationToken.None);
                if (current is not null)
                {
                    using var cleanup = await first.DeleteAsync(DeletePath(itemPath, current.Version), CancellationToken.None);
                }
            }
        }
    }
}
