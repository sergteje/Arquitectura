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
        new("WeatherForecasts", "Pronósticos", null, 1, 20, maxPageSize, "comfortable",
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
    [InlineData("Summary", "isNotEmpty")]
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
    [Fact]
    public void GroupByJson_NormalizesBlankKeysAndRoundTripsInOrder()
    {
        Parse("""{"groupBy":"  Summary  "}""").GroupBy.Should().Equal("Summary");
        Parse("""{"groupBy":"  "}""").GroupBy.Should().BeNull();
        Parse("""{"groupBy":[]}""").GroupBy.Should().BeNull();
        Parse("""{"groupBy":["  "," "]}""").GroupBy.Should().BeNull();
        Parse("""{"groupBy":[" Summary ",""," Date "]}""").GroupBy.Should().Equal("Summary", "Date");

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var request = new DataTableQueryRequestDto { GroupBy = ["Summary", "Date"] };
        var body = JsonSerializer.SerializeToElement(request, options);
        body.GetProperty("groupBy").EnumerateArray().Select(value => value.GetString())
            .Should().Equal("Summary", "Date");
        Parse(body.GetRawText()).GroupBy.Should().Equal("Summary", "Date");
        JsonSerializer.SerializeToElement(new DataTableQueryRequestDto(), options)
            .GetProperty("groupBy").ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Theory]
    [InlineData("""{"groupBy":42}""", "GroupBy must be a string or an array of strings.")]
    [InlineData("""{"groupBy":["Summary",null]}""", "GroupBy entries must be strings.")]
    [InlineData("""{"groupBy":["Summary",42]}""", "GroupBy entries must be strings.")]
    public void GroupByJson_RejectsMalformedWireShapes(string body, string message)
    {
        Action deserialize = () => Parse(body);
        deserialize.Should().Throw<JsonException>().WithMessage("*" + message + "*");
    }

    [Fact]
    public void GroupByValidator_ReportsIndexedRequiredColumn()
    {
        var result = new GetDataTableGridDataQueryValidator().Validate(new GetDataTableGridDataQuery(
            "WeatherForecasts", new DataTableQueryRequestDto { GroupBy = ["Summary", " ", "Date"] }));
        result.TryGetError(out var errors).Should().BeTrue();
        var issue = errors!.Issues.Should().ContainSingle().Which;
        issue.Field.Should().Be("Request.GroupBy[1]");
        issue.Code.Should().Be("Contract.NotEmpty");
        issue.Message.Should().Be("GroupBy column is required");
    }

    [Fact]
    public void QueryRules_EnforceLowerPageAndCompleteGroupingBoundaries()
    {
        var definition = Def();
        Error? Check(DataTableQueryRequestDto request) => DataTableQueryRules.Validate(request, definition);
        Check(new() { PageSize = 1 }).Should().BeNull();
        (Check(new() { PageSize = 0 })?.Code).Should().Be("PAGE_SIZE_OUT_OF_RANGE");
        Check(new() { GroupBy = ["Summary", "Date", "TemperatureC"], Sorting = [new() { Id = "Date" }] })
            .Should().BeNull();
        (Check(new() { GroupBy = ["Summary", "Date", "TemperatureC", "Id"] })?.Code)
            .Should().Be("INVALID_TABLE_REQUEST");
        Check(new() { GroupBy = [], Sorting = [new() { Id = "Date" }] }).Should().BeNull();

        DataTableGroupValueDto Key(string id, string value) => new() { Id = id, Value = Json(value) };
        var path = new List<DataTableGroupValueDto> { Key("Summary", "\"clouds\""), Key("Date", "\"2026-12-27\""), Key("TemperatureC", "10") };
        Check(new() { GroupBy = [], GroupPath = path }).Should().BeNull();
        (Check(new() { GroupPath = [.. path, Key("Id", "7")] })?.Code).Should().Be("INVALID_TABLE_REQUEST");
        (Check(new() { GroupPath = [null!] })?.Code).Should().Be("INVALID_TABLE_REQUEST");
        (Check(new() { GroupPath = [Key("", "1")] })?.Code).Should().Be("INVALID_TABLE_REQUEST");
        (Check(new() { GroupPath = [Key("CreatedAt", "\"2026-12-27\"")],
            Filters = [new() { Id = "missing", Operator = "equals", Value = Json("1") }] })?.Code)
            .Should().Be("INVALID_GROUP_COLUMN");
    }

    [Fact]
    public void QueryRules_MalformedNullKeysReturnStableValidationErrors()
    {
        var definition = Def();
        Error? Check(DataTableQueryRequestDto request) => DataTableQueryRules.Validate(request, definition);
        Check(new() { GroupBy = [null!] }).Should().Be(DataTableErrors.InvalidGroupColumn(string.Empty));
        Check(new() { GroupBy = [" "] }).Should().Be(DataTableErrors.InvalidGroupColumn(" "));
        Check(new() { Sorting = [new() { Id = null! }] }).Should().Be(DataTableErrors.InvalidSortColumn(string.Empty));
        Check(new() { Sorting = [new() { Id = "unknown" }] }).Should().Be(DataTableErrors.InvalidSortColumn("unknown"));
        Check(new() { Filters = [new() { Id = null!, Operator = "equals" }] })
            .Should().Be(DataTableErrors.InvalidFilterColumn(string.Empty));
        Check(new() { Filters = [new() { Id = "unknown", Operator = "equals" }] })
            .Should().Be(DataTableErrors.InvalidFilterColumn("unknown"));
        Check(new() { Filters = [new() { Id = "Summary", Operator = null! }] })
            .Should().Be(DataTableErrors.InvalidFilterOperator("Summary", string.Empty));
        Check(new() { Filters = [new() { Id = "Summary", Operator = "unknown" }] })
            .Should().Be(DataTableErrors.InvalidFilterOperator("Summary", "unknown"));
    }

    [Theory]
    [InlineData("string", "\"material\"", "1")]
    [InlineData("enum", "\"Material\"", "1")]
    [InlineData("status", "\"Open\"", "false")]
    [InlineData("integer", "17", "\"17\"")]
    [InlineData("decimal", "17.25", "\"17.25\"")]
    [InlineData("number", "17.25", "true")]
    [InlineData("currency", "17.25", "\"17.25\"")]
    [InlineData("percentage", "17.25", "{}")]
    [InlineData("boolean", "true", "\"true\"")]
    [InlineData("boolean", "false", "0")]
    [InlineData("date", "\"2026-12-27\"", "42")]
    [InlineData("datetime", "\"2026-12-27T13:45:00\"", "\"not-a-date\"")]
    [InlineData("time", "\"13:45:00\"", "42")]
    [InlineData("time", "\"13:45\"", "\"not-a-time\"")]
    [InlineData("custom", "\"text\"", "[]")]
    [InlineData("custom", "42", "{}")]
    [InlineData("custom", "true", "null")]
    [InlineData("custom", "false", "[]")]
    public void QueryRules_EnforceEverySemanticScalarType(string type, string valid, string invalid)
    {
        var definition = Def() with { Columns = [Col("Value", type, true, true, ["equals", "in", "notIn"])] };
        Error? Check(string op, string value) => DataTableQueryRules.Validate(
            new() { Filters = [new() { Id = "Value", Operator = op, Value = Json(value) }] }, definition);
        Check("equals", valid).Should().BeNull();
        Check("equals", invalid).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("in", "[" + valid + "]").Should().BeNull();
        Check("notIn", "[" + valid + "]").Should().BeNull();
        Check("in", "[" + valid + "," + invalid + "]").Should().Be(DataTableErrors.InvalidFilterValue("Value"));
    }

    [Fact]
    public void QueryRules_RejectUnknownTypeMissingValuesAndMalformedArrays()
    {
        var definition = Def() with { Columns = [Col("Value", "unsupported", true, true, ["equals"])] };
        DataTableQueryRules.Validate(new() { Filters = [new() { Id = "Value", Operator = "equals", Value = Json("1") }] },
            definition).Should().Be(DataTableErrors.InvalidFilterValue("Value"));

        definition = Def() with { Columns = [Col("Value", "number", true, true, ["equals", "between", "in", "notIn"])] };
        Error? Check(string op, JsonElement? value) => DataTableQueryRules.Validate(
            new() { Filters = [new() { Id = "Value", Operator = op, Value = value }] }, definition);
        Check("equals", null).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("equals", Json("null")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("equals", default(JsonElement)).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("in", Json("1")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("in", Json("[]")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("between", Json("[1,2]")).Should().BeNull();
        Check("between", Json("[1]")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("between", Json("[1,\"bad\"]")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("equals", Json("1e100")).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
        Check("equals", Json("1." + new string('0', 98))).Should().BeNull();
        Check("equals", Json("1." + new string('0', 99))).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
    }

    [Fact]
    public void QueryRules_AcceptExactJsonBudgetAndRejectOneExtraCharacter()
    {
        var definition = Def() with { Columns = [Col("Value", "string", true, true, ["in"])] };
        JsonElement ArrayWithTail(int tail) => JsonSerializer.SerializeToElement(
            Enumerable.Repeat(new string('x', 500), 65).Append(new string('x', tail)).ToArray());
        var atLimit = ArrayWithTail(69);
        atLimit.GetRawText().Length.Should().Be(DataTableLimits.MaxFilterValueBudget);
        var over = ArrayWithTail(70);
        over.GetRawText().Length.Should().Be(DataTableLimits.MaxFilterValueBudget + 1);
        Error? Check(JsonElement value) => DataTableQueryRules.Validate(
            new() { Filters = [new() { Id = "Value", Operator = "in", Value = value }] }, definition);
        Check(atLimit).Should().BeNull();
        Check(over).Should().Be(DataTableErrors.InvalidFilterValue("Value"));
    }

    [Fact]
    public void QueryRules_EnforceTotalGroupCountAcrossSiblingBranches()
    {
        DataTableFilterGroupDto Leaf() => new() { Operator = "and", Filters = [new() { Id = "Summary", Operator = "isEmpty" }] };
        DataTableFilterGroupDto Branch(int leaves) => new() { Operator = "or", Groups = Enumerable.Range(0, leaves).Select(_ => Leaf()).ToList() };
        Error? Check(DataTableFilterGroupDto root) => DataTableQueryRules.Validate(new() { FilterGroup = root }, Def());
        Check(new() { Operator = "and", Groups = [Branch(8), Branch(9)] }).Should().BeNull(); // 20 group nodes
        Check(new() { Operator = "and", Groups = [Branch(9), Branch(9)] }).Should().Be(DataTableErrors.InvalidTableRequest());
    }

}
