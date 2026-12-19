using System.Text.Json;
using FluentAssertions;
using FluentValidation.TestHelper;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.AspNetCore;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.DependencyInjection;
using Modules.DataTable.Persistence;
using Modules.DataTable.Policies;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableBaselineProbesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("WeatherForecasts")]
    [InlineData("weatherforecasts")]
    [InlineData("WEATHERFORECASTS")]
    [InlineData("wEaThErFoReCaStS")]
    public void Policy_AcceptsOnlyCaseVariantsOfWeatherForecasts(string key) =>
        new TableExposurePolicy().IsExposed(key).Should().BeTrue();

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
    public void Policy_DeniesEverythingElse(string key) =>
        new TableExposurePolicy().IsExposed(key).Should().BeFalse();

    [Fact]
    public void Policy_DeniesNull() =>
        new TableExposurePolicy().IsExposed(null!).Should().BeFalse();

    [Theory]
    [InlineData("Users")]
    [InlineData("users")]
    [InlineData("")]
    [InlineData(" ")]
    public async Task AllFiveHandlers_RejectUnexposedKey_WithTableNotFound_AndNeverCallRepository(string key)
    {
        var repo = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var policy = new TableExposurePolicy();

        AssertNotFound(await new GetDataTableConfigQueryHandler(repo.Object, policy)
            .Handle(new GetDataTableConfigQuery(key, 7), Token));
        AssertNotFound(await new SaveDataTableConfigCommandHandler(repo.Object, policy)
            .Handle(new SaveDataTableConfigCommand(key, 7, new SaveDataTableConfigRequestDto { PageSize = 20 }), Token));
        AssertNotFound(await new ResetDataTableConfigCommandHandler(repo.Object, policy)
            .Handle(new ResetDataTableConfigCommand(key, 7), Token));
        AssertNotFound(await new GetDataTableDataQueryHandler(repo.Object, policy)
            .Handle(new GetDataTableDataQuery(key, new DataTableRequestDto { Page = 1, PageSize = 20 }), Token));
        AssertNotFound(await new CreateDataTableExportCommandHandler(repo.Object, policy)
            .Handle(new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = key }), Token));
        repo.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handlers_AcceptMixedCaseWeatherForecasts_AndDelegateWithSameKey()
    {
        const string key = "weatherforecasts";
        var policy = new TableExposurePolicy();

        var repoConfig = new Mock<IDataTableRepository>();
        repoConfig.Setup(x => x.GetTableConfigAsync(key, 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableConfigResponseDto>.Success(new DataTableConfigResponseDto { PageSize = 20 }));
        (await new GetDataTableConfigQueryHandler(repoConfig.Object, policy)
            .Handle(new GetDataTableConfigQuery(key, 7), Token)).ShouldSucceed();

        var repoData = new Mock<IDataTableRepository>();
        repoData.Setup(x => x.GetTableDataAsync(key, It.IsAny<DataTableRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataResponseDto<Dictionary<string, object>>>.Success(new DataResponseDto<Dictionary<string, object>>()));
        (await new GetDataTableDataQueryHandler(repoData.Object, policy)
            .Handle(new GetDataTableDataQuery(key, new DataTableRequestDto { Page = 1, PageSize = 20 }), Token)).ShouldSucceed();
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
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        body.Should().Contain("\"code\":\"TABLE_NOT_FOUND\"");
        body.Should().Contain("\"status\":404");
        body.Should().Contain("Table 'Users' not found");
    }

    [Fact]
    public void ModuleRegistration_UsesSingletonExposurePolicy()
    {
        var services = new ServiceCollection();
        services.AddDataTableModule(new ConfigurationBuilder().Build());
        var descriptor = services.Single(d => d.ServiceType == typeof(ITableExposurePolicy));
        descriptor.Lifetime.Should().Be(ServiceLifetime.Singleton);
        descriptor.ImplementationType.Should().Be(typeof(TableExposurePolicy));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(101)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void BothValidators_RejectPageSizeOutside1To100_WithSameMessage(int pageSize)
    {
        new SaveDataTableConfigCommandValidator()
            .TestValidate(new SaveDataTableConfigCommand("WeatherForecasts", 1, new SaveDataTableConfigRequestDto { PageSize = pageSize }))
            .ShouldHaveValidationErrorFor(x => x.Config.PageSize)
            .WithErrorMessage("PageSize must be between 1 and 100");
        new GetDataTableDataQueryValidator()
            .TestValidate(new GetDataTableDataQuery("WeatherForecasts", new DataTableRequestDto { Page = 1, PageSize = pageSize }))
            .ShouldHaveValidationErrorFor(x => x.Request.PageSize)
            .WithErrorMessage("PageSize must be between 1 and 100");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void BothValidators_AcceptPageSize1To100Inclusive(int pageSize)
    {
        new SaveDataTableConfigCommandValidator()
            .TestValidate(new SaveDataTableConfigCommand("WeatherForecasts", 1, new SaveDataTableConfigRequestDto { PageSize = pageSize }))
            .IsValid.Should().BeTrue();
        new GetDataTableDataQueryValidator()
            .TestValidate(new GetDataTableDataQuery("WeatherForecasts", new DataTableRequestDto { Page = 1, PageSize = pageSize }))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void ConfigDto_Json_HasNoFilterOptionsSourceOrSqlText()
    {
        var dto = new DataTableConfigResponseDto
        {
            Columns = [new ColumnConfigDto("Summary", "Resumen", "string", true, true, true, true, false, 4, null, "select")]
        };
        var json = JsonSerializer.Serialize(dto, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.Should().NotContainEquivalentOf("filterOptionsSource");
        json.Should().NotContainEquivalentOf("SELECT DISTINCT");
        json.Should().Contain("\"filterType\":\"select\"");
        typeof(ColumnConfigDto).GetProperties().Select(p => p.Name)
            .Should().NotContain(name => name.Contains("FilterOptions", StringComparison.OrdinalIgnoreCase));
    }

    private static void AssertNotFound<TSuccess>(Result<TSuccess, RequestError> result)
    {
        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        error.Error.Type.Should().Be(ErrorType.NotFound);
    }
}
