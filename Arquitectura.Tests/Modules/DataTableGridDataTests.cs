using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableGridDataTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DataTableColumnDefinitionDto Column(
        string key,
        string dataType,
        bool sortable,
        bool filterable,
        bool searchable,
        string[] allowedOperators,
        bool alwaysVisible = false) =>
        new(
            Key: key,
            Title: key,
            Description: null,
            DataType: dataType,
            Renderer: null,
            Format: null,
            DefaultVisible: true,
            Order: 1,
            Width: null,
            MinWidth: null,
            MaxWidth: null,
            Alignment: null,
            Sortable: sortable,
            Filterable: filterable,
            Searchable: searchable,
            Resizable: true,
            Reorderable: true,
            Pinnable: true,
            AlwaysVisible: alwaysVisible,
            FilterType: null,
            AllowedOperators: [.. allowedOperators],
            DefaultValue: null,
            Metadata: null);

    private static DataTableDefinitionDto Definition(
        bool globalSearch = true,
        bool summarySortable = true,
        bool temperatureFilterable = true) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Pronósticos del tiempo",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(globalSearch, true, true, true, true, true, false),
            Columns:
            [
                Column("Id", "integer", true, false, false, ["equals"], alwaysVisible: true),
                Column("Date", "date", true, true, false, ["equals", "before", "after", "between", "isToday", "isThisMonth"]),
                Column("TemperatureC", "number", true, temperatureFilterable, false, ["equals", "between", "greaterThan"]),
                Column("Summary", "string", summarySortable, true, true, ["equals", "contains", "in", "isEmpty"])
            ]);

    private static JsonElement Value(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static (
        GetDataTableGridDataQueryHandler Handler,
        Mock<IGridDataProvider> Provider,
        Mock<IDataTableRepository> Repository) CreateHandler(
            DataTableDefinitionDto definition,
            PaginatedResponse<Dictionary<string, object>>? page = null)
    {
        var provider = new Mock<IGridDataProvider>();
        provider.SetupGet(x => x.TableKey).Returns("WeatherForecasts");
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                page ?? PaginatedResponse<Dictionary<string, object>>.Create(
                    [new Dictionary<string, object> { ["Id"] = 1 }],
                    1,
                    20,
                    1)));

        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));

        return (new GetDataTableGridDataQueryHandler(repository.Object, registry.Object), provider, repository);
    }

    [Fact]
    public async Task Handle_ValidRequest_ExecutesProviderAndReturnsPage()
    {
        var page = PaginatedResponse<Dictionary<string, object>>.Create(
            [new Dictionary<string, object> { ["Id"] = 1 }],
            2,
            10,
            25);
        var (handler, provider, repository) = CreateHandler(Definition(), page);
        var request = new DataTableQueryRequestDto
        {
            Page = 2,
            PageSize = 10,
            Search = "sun",
            Sorting = [new DataTableSortDto { Id = "Date", Desc = true }],
            Filters =
            [
                new DataTableFilterDto { Id = "Summary", Operator = "contains", Value = Value("\"sun\"") },
                new DataTableFilterDto { Id = "TemperatureC", Operator = "between", Value = Value("[10, 30]") }
            ]
        };

        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", request), Token);

        var response = result.ShouldSucceed();
        response.TotalCount.Should().Be(25);
        response.Page.Should().Be(2);
        response.TotalPages.Should().Be(3);
        provider.Verify(x => x.ExecuteAsync(request, It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_GroupByValidColumn_ExecutesProviderWithGrouping()
    {
        var (handler, provider, _) = CreateHandler(Definition());
        var request = new DataTableQueryRequestDto
        {
            GroupBy = ["Summary"],
            Sorting = [new DataTableSortDto { Id = "Summary", Desc = true }]
        };

        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", request), Token);

        result.ShouldSucceed();
        provider.Verify(x => x.ExecuteAsync(request, It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_MultiLevelGroupBy_ValidatesColumnsDuplicatesLimitAndGroupedSorting()
    {
        var (handler, provider, _) = CreateHandler(Definition());
        DataTableQueryRequestDto Request(List<string> groupBy, params DataTableSortDto[] sorting) =>
            new() { GroupBy = groupBy, Sorting = [.. sorting] };

        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            Request(["Summary", "Date"], new DataTableSortDto { Id = "Date", Desc = true })), Token)).ShouldSucceed();
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);

        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            Request(["Summary", "Missing"])), Token)).ShouldFail().Error.Code.Should().Be("INVALID_GROUP_COLUMN");
        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            Request(["Summary", "summary"])), Token)).ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            Request(["Summary", "Date", "TemperatureC", "Flag"])), Token)).ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            Request(["Summary", "Date"], new DataTableSortDto { Id = "TemperatureC" })), Token))
            .ShouldFail().Error.Code.Should().Be("INVALID_SORT_COLUMN");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Handle_InvalidGroupColumn_ReturnsInvalidGroupColumnWithoutProviderCall()
    {
        var (handler, provider, _) = CreateHandler(Definition());

        var result = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto { GroupBy = ["Missing"] }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_GROUP_COLUMN");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_GroupedSortingByOtherColumn_ReturnsInvalidSortColumnWithoutProviderCall()
    {
        var (handler, provider, _) = CreateHandler(Definition());

        var result = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    GroupBy = ["Summary"],
                    Sorting = [new DataTableSortDto { Id = "Date", Desc = true }]
                }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_SORT_COLUMN");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Handle_UnregisteredTable_ReturnsNotFoundWithoutCallingRepository()
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("Users")).Returns((IGridDataProvider?)null);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var handler = new GetDataTableGridDataQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("Users", new DataTableQueryRequestDto()),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_MissingDefinition_ReturnsNotFoundWithoutCallingProvider()
    {
        var provider = new Mock<IGridDataProvider>();
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound("WeatherForecasts")));
        var handler = new GetDataTableGridDataQueryHandler(repository.Object, registry.Object);

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto()),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_DefinitionWithoutColumns_ReturnsNotFoundWithoutCallingProvider()
    {
        var emptyDefinition = Definition() with { Columns = [] };
        var (handler, provider, _) = CreateHandler(emptyDefinition);

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto()),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("TABLE_NOT_FOUND");
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_PageSizeAboveDefinitionLimit_ReturnsPageSizeOutOfRange()
    {
        var (handler, provider, _) = CreateHandler(Definition());

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { PageSize = 101 }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("PAGE_SIZE_OUT_OF_RANGE");
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_SearchWhenCapabilityDisabled_ReturnsInvalidTableRequest()
    {
        var (handler, provider, _) = CreateHandler(Definition(globalSearch: false));

        var result = await handler.Handle(
            new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { Search = "sun" }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_UnsortableColumn_ReturnsInvalidSortColumn()
    {
        var (handler, provider, _) = CreateHandler(Definition(summarySortable: false));

        var result = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto { Sorting = [new DataTableSortDto { Id = "Summary" }] }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_SORT_COLUMN");
        provider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Handle_DuplicateSort_ReturnsInvalidTableRequest()
    {
        var (handler, _, _) = CreateHandler(Definition());

        var result = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Sorting =
                    [
                        new DataTableSortDto { Id = "Date" },
                        new DataTableSortDto { Id = "date", Desc = true }
                    ]
                }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
    }

    [Fact]
    public async Task Handle_UnfilterableOrUnknownColumn_ReturnsInvalidFilterColumn()
    {
        var (handler, _, _) = CreateHandler(Definition(temperatureFilterable: false));

        var unfilterable = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "TemperatureC", Operator = "equals", Value = Value("20") }]
                }),
            Token);
        unfilterable.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_COLUMN");

        var (handler2, _, _) = CreateHandler(Definition());
        var unknown = await handler2.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "Missing", Operator = "equals", Value = Value("1") }]
                }),
            Token);
        unknown.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_COLUMN");
    }

    [Fact]
    public async Task Handle_OperatorNotAllowed_ReturnsInvalidFilterOperator()
    {
        var (handler, _, _) = CreateHandler(Definition());

        var result = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "Summary", Operator = "greaterThan", Value = Value("10") }]
                }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_OPERATOR");
    }

    [Fact]
    public async Task Handle_InvalidFilterValueShapes_ReturnInvalidFilterValue()
    {
        var (handler, _, _) = CreateHandler(Definition());

        var scalarBetween = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "TemperatureC", Operator = "between", Value = Value("10") }]
                }),
            Token);
        scalarBetween.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_VALUE");

        var invalidDate = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "Date", Operator = "equals", Value = Value("\"not-a-date\"") }]
                }),
            Token);
        invalidDate.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_VALUE");

        var emptyWithValue = await handler.Handle(
            new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto
                {
                    Filters = [new DataTableFilterDto { Id = "Summary", Operator = "isEmpty", Value = Value("\"x\"") }]
                }),
            Token);
        emptyWithValue.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_VALUE");
    }

    [Fact]
    public void GroupPath_ValidatesSharedColumnsWithoutConsumingFilterBudget()
    {
        var filters = Enumerable.Range(0, DataTableLimits.MaxFilters)
            .Select(_ => new DataTableFilterDto { Id = "Summary", Operator = "contains", Value = Value("\"x\"") })
            .ToList();

        DataTableQueryRequestDto Request(params DataTableGroupValueDto[] path) =>
            new() { Filters = filters, GroupPath = [.. path] };

        var definition = Definition();
        var id = new DataTableGroupValueDto { Id = "Id", Value = Value("1") };
        var empty = new DataTableGroupValueDto { Id = "Summary", Value = Value("\"\"") };
        var nullKey = new DataTableGroupValueDto { Id = "Summary", Value = Value("null") };

        DataTableQueryRules.Validate(Request(id, empty), definition).Should().BeNull();
        DataTableQueryRules.Validate(Request(id, nullKey), definition).Should().BeNull();
        DataTableQueryRules.Validate(Request(id, id), definition).Should().NotBeNull();
        DataTableQueryRules.Validate(Request(), definition).Should().NotBeNull();
        DataTableQueryRules.Validate(Request(new DataTableGroupValueDto { Id = "Missing", Value = Value("1") }), definition)
            .Should().NotBeNull();
        DataTableQueryRules.Validate(Request(new DataTableGroupValueDto { Id = "Id", Value = Value("\"bad\"") }), definition)
            .Should().NotBeNull();
        DataTableQueryRules.Validate(new DataTableQueryRequestDto { GroupBy = ["Id"], GroupPath = [id] }, definition)
            .Should().NotBeNull();
    }

    [Fact]
    public void FilterValues_EnforceScalarArrayAndCombinedBudgets()
    {
        var definition = Definition();
        Error? Validate(params DataTableFilterDto[] filters) => DataTableQueryRules.Validate(
            new DataTableQueryRequestDto { Filters = [.. filters] }, definition);
        DataTableFilterDto Contains(int length) => new()
        {
            Id = "Summary", Operator = "contains", Value = JsonSerializer.SerializeToElement(new string('x', length))
        };
        DataTableFilterDto In(int length, int scalarLength = 1) => new()
        {
            Id = "Summary", Operator = "in",
            Value = JsonSerializer.SerializeToElement(Enumerable.Repeat(new string('x', scalarLength), length))
        };

        Validate(Contains(DataTableLimits.MaxFilterStringLength)).Should().BeNull();
        Validate(Contains(DataTableLimits.MaxFilterStringLength + 1)).Should().NotBeNull();
        var overSqlJsonLimit = Validate(Contains(4001));
        overSqlJsonLimit.Should().NotBeNull();
        (overSqlJsonLimit?.Code).Should().Be("INVALID_FILTER_VALUE");
        Validate(In(DataTableLimits.MaxFilterArrayLength)).Should().BeNull();
        Validate(In(DataTableLimits.MaxFilterArrayLength + 1)).Should().NotBeNull();
        Validate(In(100, 500)).Should().NotBeNull();
        Validate([.. Enumerable.Repeat(Contains(1), DataTableLimits.MaxFilters + 1)]).Should().NotBeNull();
        DataTableQueryRules.Validate(new DataTableQueryRequestDto
        {
            FilterGroup = new DataTableFilterGroupDto { Operator = "or", Filters = [Contains(501)] }
        }, definition).Should().NotBeNull();
    }

    [Fact]
    public void GridDataQueryValidator_RejectsInvalidShape()
    {
        var validator = new GetDataTableGridDataQueryValidator();

        validator.TestValidate(new GetDataTableGridDataQuery(string.Empty, new DataTableQueryRequestDto()))
            .ShouldHaveValidationErrorFor(x => x.TableKey);
        validator.TestValidate(new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { Page = 0 }))
            .ShouldHaveValidationErrorFor(x => x.Request.Page);
        validator.TestValidate(new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { PageSize = 0 }))
            .ShouldHaveValidationErrorFor(x => x.Request.PageSize);
        validator.TestValidate(new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto { Search = new string('x', DataTableLimits.MaxSearchLength + 1) }))
            .ShouldHaveValidationErrorFor(x => x.Request.Search);
        validator.TestValidate(new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto { Sorting = [new DataTableSortDto { Id = string.Empty }] }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new GetDataTableGridDataQuery(
                "WeatherForecasts",
                new DataTableQueryRequestDto { Filters = [new DataTableFilterDto { Id = "Summary", Operator = string.Empty }] }))
            .IsValid.Should().BeFalse();
        validator.TestValidate(new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto()))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Provider_WhenConnectionFails_LogsAndReturnsDataError()
    {
        var logger = new RecordingLogger<WeatherForecastGridDataProvider>();
        var provider = new WeatherForecastGridDataProvider(new ThrowingConnectionFactory(), logger);

        var result = await provider.ExecuteAsync(new DataTableQueryRequestDto(), Definition(), Token);

        var error = result.ShouldFail();
        error.Code.Should().Be("DATA_ERROR");
        logger.Entries.Should().ContainSingle();
    }
}

