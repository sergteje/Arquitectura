using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Moq;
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

/// <summary>Verifier probes for S10/S11/S12/S14/S17 data-provider and request-shape contracts.</summary>
public class DataTableDataProbeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static DataTableColumnDefinitionDto Col(string key, string type, bool sortable, bool filterable, string[] ops) =>
        new(key, key, null, type, null, null, true, 1, null, null, null, null, sortable, filterable, false,
            true, true, true, false, null, [.. ops], null, null);

    private static DataTableDefinitionDto Def(int maxPageSize = 100) =>
        new("WeatherForecasts", "PronÃ³sticos", null, 1, 20, maxPageSize, "comfortable",
            new DataTableCapabilitiesDto(true, true, true, true, true, true, false),
            [
                Col("Id", "integer", true, false, ["equals"]),
                Col("Date", "date", true, true, ["equals", "before", "after", "between", "isToday", "isThisMonth"]),
                Col("TemperatureC", "number", true, true, ["equals", "notEquals", "greaterThan", "greaterThanOrEqual", "lessThan", "lessThanOrEqual", "between"]),
                Col("Summary", "string", true, true, ["equals", "notEquals", "contains", "notContains", "startsWith", "endsWith", "isEmpty", "isNotEmpty"]),
                Col("Flag", "boolean", false, true, ["isTrue", "isFalse"])
            ]);

    private static (GetDataTableGridDataQueryHandler Handler, Mock<IGridDataProvider> Provider) NewHandler(DataTableDefinitionDto? def = null)
    {
        var provider = new Mock<IGridDataProvider>();
        provider.SetupGet(x => x.TableKey).Returns("WeatherForecasts");
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create([], 1, 20, 0)));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(def ?? Def()));
        return (new GetDataTableGridDataQueryHandler(repository.Object, new GridDataProviderRegistry([provider.Object])), provider);
    }

    private static DataTableQueryRequestDto Parse(string json) =>
        JsonSerializer.Deserialize<DataTableQueryRequestDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Theory]
    [InlineData("{\"sorting\":null}")]
    [InlineData("{\"filters\":null}")]
    [InlineData("{\"sorting\":[null]}")]
    [InlineData("{\"filters\":[null]}")]
    public async Task NullShape_RejectedByValidatorAndHandlerWithoutProviderCall(string body)
    {
        var dto = Parse(body);
        var validator = new GetDataTableGridDataQueryValidator();
        validator.TestValidate(new GetDataTableGridDataQuery("WeatherForecasts", dto)).IsValid.Should().BeFalse();

        var (handler, provider) = NewHandler();
        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", dto), Token);
        result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Date", "isToday")]
    [InlineData("Date", "isThisMonth")]
    [InlineData("Flag", "isTrue")]
    [InlineData("Flag", "isFalse")]
    public async Task UnaryFilterOperator_AcceptsMissingValue(string column, string op)
    {
        var (handler, _) = NewHandler();
        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts",
            new DataTableQueryRequestDto { Filters = [new DataTableFilterDto { Id = column, Operator = op }] }), Token);
        result.ShouldSucceed();
    }

    [Fact]
    public void Validator_EnforcesShapeBounds()
    {
        var validator = new GetDataTableGridDataQueryValidator();
        void Valid(bool expected, DataTableQueryRequestDto request) =>
            validator.TestValidate(new GetDataTableGridDataQuery("WeatherForecasts", request)).IsValid.Should().Be(expected);

        Valid(true, new DataTableQueryRequestDto());
        Valid(false, new DataTableQueryRequestDto { Page = 0 });
        Valid(false, new DataTableQueryRequestDto { PageSize = 0 });
        Valid(true, new DataTableQueryRequestDto { Search = new string('s', 200) });
        Valid(false, new DataTableQueryRequestDto { Search = new string('s', 201) });
        Valid(true, new DataTableQueryRequestDto { Sorting = Enumerable.Range(0, 5).Select(i => new DataTableSortDto { Id = "C" + i }).ToList() });
        Valid(false, new DataTableQueryRequestDto { Sorting = Enumerable.Range(0, 6).Select(i => new DataTableSortDto { Id = "C" + i }).ToList() });
        Valid(true, new DataTableQueryRequestDto { Filters = Enumerable.Range(0, 20).Select(i => new DataTableFilterDto { Id = "C", Operator = "equals" }).ToList() });
        Valid(false, new DataTableQueryRequestDto { Filters = Enumerable.Range(0, 21).Select(i => new DataTableFilterDto { Id = "C", Operator = "equals" }).ToList() });
        Valid(true, new DataTableQueryRequestDto { Sorting = [new DataTableSortDto { Id = new string('a', 100) }] });
        Valid(false, new DataTableQueryRequestDto { Sorting = [new DataTableSortDto { Id = new string('a', 101) }] });
        Valid(true, new DataTableQueryRequestDto { Filters = [new DataTableFilterDto { Id = new string('a', 100), Operator = new string('o', 50) }] });
        Valid(false, new DataTableQueryRequestDto { Filters = [new DataTableFilterDto { Id = new string('a', 101), Operator = "equals" }] });
        Valid(false, new DataTableQueryRequestDto { Filters = [new DataTableFilterDto { Id = "Summary", Operator = new string('o', 51) }] });
        Valid(true, new DataTableQueryRequestDto { GroupBy = [new string('g', 100)] });
        Valid(false, new DataTableQueryRequestDto { GroupBy = [new string('g', 101)] });
        Valid(true, new DataTableQueryRequestDto { GroupBy = ["Summary", "Date", "TemperatureC"] });
        Valid(false, new DataTableQueryRequestDto { GroupBy = ["Summary", "Date", "TemperatureC", "Flag"] });
    }

    [Fact]
    public void GroupByJson_AcceptsLegacyStringAndOrderedArray()
    {
        Parse("{\"groupBy\":\"Summary\"}").GroupBy.Should().Equal("Summary");
        Parse("{\"groupBy\":[\"Summary\",\"Date\"]}").GroupBy.Should().Equal("Summary", "Date");
        Parse("{\"groupBy\":null}").GroupBy.Should().BeNull();
        Parse("{}").GroupBy.Should().BeNull();
    }

    [Fact]
    public async Task NestedFilterGroup_ReachesProviderWithItsOperatorsAndLegacyFiltersIntact()
    {
        const string body = """
            {
                "filters": [{"id":"Summary","operator":"contains","value":"forecast"}],
                "filterGroup": {
                    "operator":"or",
                    "filters":[{"id":"TemperatureC","operator":"greaterThan","value":25}],
                    "groups":[{"operator":"and","filters":[
                        {"id":"Summary","operator":"equals","value":"Cool forecast"},
                        {"id":"TemperatureC","operator":"lessThan","value":10}
                    ]}]
                }
            }
            """;
        var (handler, provider) = NewHandler();
        DataTableQueryRequestDto? received = null;
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .Callback<DataTableQueryRequestDto, DataTableDefinitionDto, CancellationToken>((request, _, _) => received = request)
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create([], 1, 20, 0)));

        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", Parse(body)), Token);

        result.ShouldSucceed();
        received.Should().NotBeNull();
        var json = JsonSerializer.SerializeToElement(received, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        json.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be("forecast");
        var root = json.GetProperty("filterGroup");
        root.GetProperty("operator").GetString().Should().Be("or");
        root.GetProperty("groups")[0].GetProperty("operator").GetString().Should().Be("and");
        root.GetProperty("groups")[0].GetProperty("filters").GetArrayLength().Should().Be(2);
    }

    [Theory]
    [InlineData("""{"operator":"or"}""", "INVALID_TABLE_REQUEST")]
    [InlineData("""{"operator":"xor","filters":[{"id":"Summary","operator":"isEmpty"}]}""", "INVALID_TABLE_REQUEST")]
    [InlineData("""{"operator":"and","groups":[null]}""", "INVALID_TABLE_REQUEST")]
    [InlineData("""{"operator":"and","groups":[{"operator":"or","filters":[{"id":"Id","operator":"equals","value":1}]}]}""", "INVALID_FILTER_COLUMN")]
    [InlineData("""{"operator":"and","filters":[{"id":"TemperatureC","operator":"greaterThan","value":"warm"}]}""", "INVALID_FILTER_VALUE")]
    public async Task InvalidNestedFilterGroup_IsRejectedWithoutCallingProvider(string group, string code)
    {
        var (handler, provider) = NewHandler();
        var dto = Parse($"{{\"filterGroup\":{group}}}");

        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", dto), Token);

        result.ShouldFail().Error.Code.Should().Be(code);
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task FilterTreeBounds_CountNestedAndFlatRulesTogether()
    {
        var (handler, provider) = NewHandler();
        const string rule = """{"id":"Summary","operator":"isEmpty"}""";
        const string groupWithRule = $$"""{"operator":"and","filters":[{{rule}}]}""";
        string Nested(int levels) => levels == 1
            ? groupWithRule
            : $$"""{"operator":"and","groups":[{{Nested(levels - 1)}}]}""";
        Task<Result<PaginatedResponse<Dictionary<string, object>>, RequestError>> Query(string body) =>
            handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", Parse(body)), Token).AsTask();

        (await Query($$"""{"filterGroup":{{Nested(4)}}}""")).ShouldSucceed();
        (await Query($$"""{"filterGroup":{{Nested(5)}}}"""))
            .ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");

        var atLimit = string.Join(",", Enumerable.Repeat(rule, 19));
        var overLimit = string.Join(",", Enumerable.Repeat(rule, 20));
        (await Query($$"""{"filters":[{{atLimit}}],"filterGroup":{{groupWithRule}}}""")).ShouldSucceed();
        (await Query($$"""{"filters":[{{overLimit}}],"filterGroup":{{groupWithRule}}}"""))
            .ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task DefinitionMaxPageSize_IsBoundaryForNewEndpoint()
    {
        var (handler, provider) = NewHandler(Def(maxPageSize: 25));
        (await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { PageSize = 25 }), Token))
            .ShouldSucceed();
        var over = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", new DataTableQueryRequestDto { PageSize = 26 }), Token);
        over.ShouldFail().Error.Code.Should().Be("PAGE_SIZE_OUT_OF_RANGE");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public void NewValidationErrors_MapTo400_AndTableNotFoundTo404()
    {
        ResultStatus.Map(DataTableErrors.InvalidSortColumn("x")).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidFilterColumn("x")).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidFilterOperator("x", "y")).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidFilterValue("x")).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidGroupColumn("x")).Should().Be(400);
        ResultStatus.Map(DataTableErrors.InvalidTableRequest()).Should().Be(400);
        ResultStatus.Map(DataTableErrors.PageSizeOutOfRange(100)).Should().Be(400);
        ResultStatus.Map(DataTableErrors.TableNotFound("x")).Should().Be(404);
    }
}

