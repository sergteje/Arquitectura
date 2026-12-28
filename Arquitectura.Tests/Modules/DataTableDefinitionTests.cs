using System.Text.Json;
using FluentAssertions;
using Moq;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableDefinitionTests
{
    private static readonly IGridDataProviderRegistry Registry = TestGridRegistries.WithWeatherForecasts();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DataTableColumnDefinitionDto SampleColumn(JsonElement? metadata = null) =>
        new(
            Key: "Date",
            Title: "Fecha",
            Description: null,
            DataType: "date",
            Renderer: "date",
            Format: null,
            DefaultVisible: true,
            Order: 2,
            Width: 130,
            MinWidth: 100,
            MaxWidth: 200,
            Alignment: "left",
            Sortable: true,
            Filterable: true,
            Searchable: false,
            Resizable: true,
            Reorderable: true,
            Pinnable: true,
            AlwaysVisible: false,
            FilterType: "daterange",
            AllowedOperators: ["equals", "before", "after", "between", "isToday", "isThisMonth"],
            DefaultValue: null,
            Metadata: metadata);

    private static DataTableDefinitionDto SampleDefinition(JsonElement? metadata = null) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Pronósticos del tiempo",
            Description: "Pronósticos registrados",
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(
                GlobalSearch: true,
                ColumnReorder: true,
                ColumnResize: true,
                ColumnVisibility: true,
                ColumnPinning: true,
                Selection: true,
                Export: false),
            Columns: [SampleColumn(metadata)]);

    [Fact]
    public async Task List_ReturnsOnlyDefinitionsExposedByThePolicy()
    {
        var summaries = new List<DataTableDefinitionSummaryDto>
        {
            new("WeatherForecasts", "Pronósticos del tiempo", null, 1),
            new("Users", "Usuarios", null, 1)
        };
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<DataTableDefinitionSummaryDto>>.Success(summaries));
        var handler = new GetDataTableDefinitionsQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableDefinitionsQuery(), Token);

        result.ShouldSucceed().Should().ContainSingle()
            .Which.TableKey.Should().Be("WeatherForecasts");
    }

    [Fact]
    public async Task Definition_ForUnexposedTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableDefinitionQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableDefinitionQuery("Users"), Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        error.Error.Type.Should().Be(ErrorType.NotFound);
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Definition_WhenRepositoryReportsMissingTable_ReturnsNotFound()
    {
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound("WeatherForecasts")));
        var handler = new GetDataTableDefinitionQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableDefinitionQuery("WeatherForecasts"), Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
    }

    [Fact]
    public async Task Definition_ForExposedTable_ReturnsRepositoryDefinition()
    {
        var definition = SampleDefinition();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
        var handler = new GetDataTableDefinitionQueryHandler(repository.Object, Registry);

        var result = await handler.Handle(new GetDataTableDefinitionQuery("WeatherForecasts"), Token);

        var response = result.ShouldSucceed();
        response.TableKey.Should().Be("WeatherForecasts");
        response.DefinitionVersion.Should().Be(1);
        response.Columns.Should().ContainSingle(column => column.Key == "Date");
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void DefinitionValidator_RequiresTableKey()
    {
        var validator = new GetDataTableDefinitionQueryValidator();

        validator.TestValidate(new GetDataTableDefinitionQuery(string.Empty))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
        validator.TestValidate(new GetDataTableDefinitionQuery("WeatherForecasts"))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void Operators_DefaultsFollowDataType()
    {
        DataTableOperators.Defaults("string").Should().Equal("equals", "notEquals", "contains", "notContains", "startsWith", "endsWith", "isEmpty", "isNotEmpty");
        DataTableOperators.Defaults("number").Should().Equal(
            "equals", "notEquals", "greaterThan", "greaterThanOrEqual", "lessThan", "lessThanOrEqual", "between");
        DataTableOperators.Defaults("date").Should().Equal(
            "equals", "before", "after", "between", "isToday", "isThisMonth");
        DataTableOperators.Defaults("boolean").Should().Equal("isTrue", "isFalse");
        DataTableOperators.Defaults("status").Should().Equal("equals", "notEquals", "in", "notIn");
        DataTableOperators.Defaults("custom").Should().BeEmpty();
        DataTableOperators.Defaults(null).Should().BeEmpty();
        DataTableOperators.Defaults("time").Should().Equal("equals", "before", "after", "between");
        foreach (var type in new[] { "integer", "decimal", "currency", "percentage", "NUMBER" })
            DataTableOperators.Defaults(type).Should().Equal("equals", "notEquals", "greaterThan", "greaterThanOrEqual", "lessThan", "lessThanOrEqual", "between");
        DataTableOperators.Defaults("DateTime").Should().Equal("equals", "before", "after", "between", "isToday", "isThisMonth");
        DataTableOperators.Defaults("enum").Should().Equal("equals", "notEquals", "in", "notIn");
    }

    [Fact]
    public void Operators_ResolveKeepsConfiguredListsIncludingEmpty()
    {
        DataTableOperators.Resolve("date", null).Should().Equal(
            "equals", "before", "after", "between", "isToday", "isThisMonth");
        DataTableOperators.Resolve("string", ["equals"]).Should().Equal("equals");
        DataTableOperators.Resolve("string", []).Should().BeEmpty();
    }

    [Fact]
    public void DefinitionDto_SerializesContractShapeWithoutFilterOptionsSource()
    {
        using var metadataDocument = JsonDocument.Parse("""{"options":[{"value":"Hot","label":"Hot"}]}""");
        var definition = SampleDefinition(metadataDocument.RootElement.Clone());

        var json = JsonSerializer.Serialize(definition, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var parsed = JsonDocument.Parse(json);
        var root = parsed.RootElement;

        json.Should().NotContainEquivalentOf("filterOptionsSource");
        root.GetProperty("tableKey").GetString().Should().Be("WeatherForecasts");
        root.GetProperty("capabilities").GetProperty("globalSearch").GetBoolean().Should().BeTrue();
        var column = root.GetProperty("columns")[0];
        column.GetProperty("key").GetString().Should().Be("Date");
        column.GetProperty("defaultVisible").GetBoolean().Should().BeTrue();
        column.GetProperty("alwaysVisible").GetBoolean().Should().BeFalse();
        column.GetProperty("allowedOperators").GetArrayLength().Should().Be(6);
        column.GetProperty("metadata").ValueKind.Should().Be(JsonValueKind.Object);
        column.GetProperty("metadata").GetProperty("options")[0].GetProperty("value").GetString().Should().Be("Hot");
    }
    [Fact]
    public void Registry_OnlyResolvesRegisteredSharedProviders()
    {
        var weather = new StubGridDataProvider();
        var protectedProvider = new StubGridDataProvider("LabRequests");
        var registry = new GridDataProviderRegistry([weather, protectedProvider]);
        registry.IsRegistered("weatherforecasts").Should().BeTrue();
        registry.Resolve("weatherforecasts").Should().BeSameAs(weather);
        foreach (var key in new string?[] { null, "Users", "LabRequests" })
        {
            registry.IsRegistered(key).Should().BeFalse();
            registry.Resolve(key).Should().BeNull();
        }
        var empty = new GridDataProviderRegistry([]);
        empty.IsRegistered("WeatherForecasts").Should().BeFalse();
        empty.Resolve("WeatherForecasts").Should().BeNull();
    }
}
