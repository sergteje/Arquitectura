using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableBaselineProbesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IGridDataProviderRegistry NewRegistry() => TestGridRegistries.WithWeatherForecasts();

    [Theory]
    [InlineData("WeatherForecasts")]
    [InlineData("weatherforecasts")]
    [InlineData("WEATHERFORECASTS")]
    [InlineData("wEaThErFoReCaStS")]
    public void Registry_AcceptsOnlyCaseVariantsOfWeatherForecasts(string key)
    {
        var registry = NewRegistry();
        registry.IsRegistered(key).Should().BeTrue();
        registry.Resolve(key).Should().NotBeNull();
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("users")]
    [InlineData("Employees")]
    [InlineData("WeatherForecastsX")]
    [InlineData(" WeatherForecasts")]
    [InlineData("WeatherForecasts ")]
    [InlineData("WeatherForecasts;DROP TABLE Users")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Registry_DeniesEverythingElse(string key)
    {
        var registry = NewRegistry();
        registry.IsRegistered(key).Should().BeFalse();
        registry.Resolve(key).Should().BeNull();
    }

    [Fact]
    public void Registry_DeniesNull()
    {
        var registry = NewRegistry();
        registry.IsRegistered(null).Should().BeFalse();
        registry.Resolve(null).Should().BeNull();
    }

    [Theory]
    [InlineData("Users")]
    [InlineData("users")]
    [InlineData("")]
    [InlineData(" ")]
    public async Task Handlers_RejectUnexposedKey_WithTableNotFound_AndNeverCallRepository(string key)
    {
        var repo = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var registry = NewRegistry();

        AssertNotFound(await new GetDataTableGridDataQueryHandler(repo.Object, registry)
            .Handle(new GetDataTableGridDataQuery(key, new DataTableQueryRequestDto { Page = 1, PageSize = 20 }), Token));
        AssertNotFound(await new CreateDataTableExportCommandHandler(repo.Object, registry, new Mock<IExportJobQueue>().Object)
            .Handle(new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = key }), Token));
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task TableNotFound_MapsTo404ProblemDetailsWithCode()
    {
        var error = DataTableErrors.TableNotFound("Users");
        ResultStatus.Map(error).Should().Be(404);

        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        await error.ToProblemHttpResult().ExecuteAsync(context);

        context.Response.StatusCode.Should().Be(404);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync(Token);
        body.Should().Contain("\"code\":\"TABLE_NOT_FOUND\"");
        body.Should().Contain("\"status\":404");
        body.Should().Contain("Table 'Users' not found");
    }

    [Fact]
    public void ModuleRegistration_UsesScopedProviderRegistryAndWeatherProvider()
    {
        var services = new ServiceCollection();
        services.AddDataTableModule(new ConfigurationBuilder().Build());
        var descriptor = services.Single(d => d.ServiceType == typeof(IGridDataProviderRegistry));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Scoped);
        descriptor.ImplementationType.Should().Be(typeof(GridDataProviderRegistry));
        services.Should().Contain(d => d.ServiceType == typeof(IGridDataProvider)
            && d.ImplementationType == typeof(WeatherForecastGridDataProvider));
    }

    private static void AssertNotFound<TSuccess>(Result<TSuccess, RequestError> result)
    {
        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        error.Error.Type.Should().Be(ErrorType.NotFound);
    }
}
