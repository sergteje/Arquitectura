using System.Reflection;
using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Pagination;
using Microsoft.Extensions.Options;
using Modules.DataTable.Infrastructure.Jobs;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Infrastructure.Persistence.Providers;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class VerifierNestedFilterProbes
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static JsonElement Value(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static DataTableColumnDefinitionDto Col(string key, string type, bool sortable, bool filterable, string[] ops) =>
        new(key, key, null, type, null, null, true, 1, null, null, null, null, sortable, filterable, false,
            true, true, true, false, null, [.. ops], null, null);

    private static DataTableDefinitionDto Def() =>
        new("WeatherForecasts", "Pronosticos", null, 1, 20, 100, "comfortable",
            new DataTableCapabilitiesDto(true, true, true, true, true, true, true),
            [
                Col("Id", "integer", true, false, ["equals"]),
                Col("Date", "date", true, true, ["equals", "before", "after", "between", "isToday", "isThisMonth"]),
                Col("TemperatureC", "number", true, true, ["equals", "greaterThan", "lessThan", "between"]),
                Col("Summary", "string", true, true, ["equals", "contains", "in", "isEmpty"]),
                Col("Flag", "boolean", false, true, ["isTrue", "isFalse"])
            ]);

    private static (GetDataTableGridDataQueryHandler Handler, Mock<IGridDataProvider> Provider) QueryHandler()
    {
        var provider = new Mock<IGridDataProvider>();
        provider.SetupGet(x => x.TableKey).Returns("WeatherForecasts");
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create([], 1, 20, 0)));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Def()));
        return (new GetDataTableGridDataQueryHandler(repository.Object, new GridDataProviderRegistry([provider.Object])), provider);
    }

    private static DataTableQueryRequestDto ParseQuery(string json) =>
        JsonSerializer.Deserialize<DataTableQueryRequestDto>(json, Web)!;

    private static DataTableFilterDto Rule(string id = "Summary", string op = "isEmpty", JsonElement? value = null) =>
        new() { Id = id, Operator = op, Value = value };

    private static DataTableFilterGroupDto Group(
        string op,
        List<DataTableFilterDto>? filters = null,
        List<DataTableFilterGroupDto>? groups = null) =>
        new() { Operator = op, Filters = filters ?? [], Groups = groups ?? [] };

    [Fact]
    public void ExportPayload_RoundTripsLegacyArrayByteIdenticalAndGroupedTree()
    {
        var flat = new List<DataTableFilterDto>
        {
            Rule("Summary", "contains", Value("\"rain\"")),
            Rule("TemperatureC", "greaterThan", Value("20"))
        };
        var legacyJson = ExportFilterPayload.Write(new DataTableQueryRequestDto { Filters = flat });
        legacyJson.Should().Be(JsonSerializer.Serialize(flat, Web), "flat exports keep the persisted array shape");
        using (var doc = JsonDocument.Parse(legacyJson))
        {
            doc.RootElement.ValueKind.Should().Be(JsonValueKind.Array);
        }
        var (legacyRead, legacyGroup) = ExportFilterPayload.Read(legacyJson);
        JsonSerializer.Serialize(legacyRead, Web).Should().Be(JsonSerializer.Serialize(flat, Web));
        legacyGroup.Should().BeNull();

        var group = Group("or",
            [Rule("Summary", "contains", Value("\"sun\""))],
            [Group("and",
                [Rule("TemperatureC", "lessThan", Value("10")), Rule("Summary", "equals", Value("\"Cold\""))])]);
        var groupedRequest = new DataTableQueryRequestDto { Filters = flat, FilterGroup = group };
        var groupedJson = ExportFilterPayload.Write(groupedRequest);
        using (var doc = JsonDocument.Parse(groupedJson))
        {
            doc.RootElement.ValueKind.Should().Be(JsonValueKind.Object);
            doc.RootElement.TryGetProperty("filters", out _).Should().BeTrue();
            doc.RootElement.TryGetProperty("filterGroup", out var nested).Should().BeTrue();
            nested.GetProperty("operator").GetString().Should().Be("or");
            nested.GetProperty("groups")[0].GetProperty("operator").GetString().Should().Be("and");
        }
        var (groupedFilters, groupedGroup) = ExportFilterPayload.Read(groupedJson);
        JsonSerializer.Serialize(groupedFilters, Web).Should().Be(JsonSerializer.Serialize(flat, Web));
        JsonSerializer.Serialize(groupedGroup, Web).Should().Be(JsonSerializer.Serialize(group, Web));
        var replayed = ExportFilterPayload.Write(new DataTableQueryRequestDto { Filters = groupedFilters, FilterGroup = groupedGroup });
        replayed.Should().Be(groupedJson, "persisted grouped export payload must replay to the same shape");
    }

    [Theory]
    [InlineData("""{"filters":[]}""")]
    [InlineData("""{"filters":[],"filterGroup":null}""")]
    [InlineData("""{"filters":null,"filterGroup":{"operator":"and","filters":[],"groups":[]}}""")]
    public void ExportPayload_MalformedGroupedEnvelope_IsRejected(string json)
    {
        FluentActions.Invoking(() => ExportFilterPayload.Read(json))
            .Should().Throw<JsonException>();
    }

    [Fact]
    public void GridProvider_SqlJson_UsesProgramEnvelopeForGroupedAndLegacyArrayForFlat()
    {
        var method = typeof(WeatherForecastGridDataProvider).Assembly
            .GetType("Modules.DataTable.Infrastructure.Persistence.Providers.GridQueryPayload",throwOnError:true)!
            .GetMethod("SerializeFilters", BindingFlags.NonPublic | BindingFlags.Static)!;
        string Serialize(DataTableQueryRequestDto request) => (string)method.Invoke(null, [request])!;

        var flat = new List<DataTableFilterDto> { Rule("Summary", "contains", Value("\"wind\"")) };
        var legacyJson = Serialize(new DataTableQueryRequestDto { Filters = flat });
        legacyJson.Should().Be(JsonSerializer.Serialize(flat, Web));

        var group = Group("or",
            [Rule("TemperatureC", "greaterThan", Value("25"))],
            [Group("and", [Rule("Summary", "equals", Value("\"Cool\"")), Rule("TemperatureC", "lessThan", Value("10"))])]);
        var grouped = new DataTableQueryRequestDto
        {
            Filters = [Rule("Flag", "isTrue")],
            FilterGroup = group
        };
        var sqlJson = Serialize(grouped);
        using var doc = JsonDocument.Parse(sqlJson);
        doc.RootElement.TryGetProperty("filters", out var filters).Should().BeTrue();
        doc.RootElement.TryGetProperty("program", out var program).Should().BeTrue();
        filters.GetArrayLength().Should().Be(4);
        program.EnumerateArray().Select(x => x.GetInt32()).Should().Equal(0, 1, 2, -1, -2, 3, -1);
    }

    [Fact]
    public async Task Query_GroupCountBoundary_20Allowed_21Rejected()
    {
        const string rule = """{"id":"Summary","operator":"isEmpty"}""";
        string Child() => $$"""{"operator":"and","filters":[{{rule}}]}""";
        string WithChildren(int count) =>
            "{\"filterGroup\":{\"operator\":\"and\",\"groups\":[" + string.Join(",", Enumerable.Repeat(Child(), count)) + "]}}";

        var (handler, provider) = QueryHandler();
        var allowed = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", ParseQuery(WithChildren(19))), Token);
        allowed.ShouldSucceed();
        var rejected = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", ParseQuery(WithChildren(20))), Token);
        rejected.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("""{"filterGroup":{"operator":"and"}}""", false)]
    [InlineData("""{"filterGroup":{"operator":"AND","filters":[{"id":"Summary","operator":"isEmpty"}]}}""", false)]
    [InlineData("""{"filterGroup":{"operator":"and","groups":[{"operator":"or"}]}}""", false)]
    [InlineData("""{"filterGroup":{"operator":"and","groups":[null]}}""", false)]
    [InlineData("""{"filterGroup":{"operator":"and","groups":[{"operator":"or","filters":[{"id":"Missing","operator":"isEmpty"}]}]}}""", false)]
    [InlineData("""{"filterGroup":{"operator":"and","groups":[{"operator":"or","filters":[{"id":"Summary","operator":"isNotEmpty","value":"x"}]}]}}""", false)]
    [InlineData("""{"filters":[],"filterGroup":{"operator":"and","filters":[{"id":"Summary","operator":"isEmpty"}]}}""", true)]
    public async Task Query_MalformedGroupShapes_AreRejected(string body, bool expected)
    {
        var (handler, provider) = QueryHandler();
        var result = await handler.Handle(new GetDataTableGridDataQuery("WeatherForecasts", ParseQuery(body)), Token);
        if (expected)
        {
            result.ShouldSucceed();
        }
        else
        {
            result.ShouldFail().Error.Code.Should().BeOneOf("INVALID_TABLE_REQUEST", "INVALID_FILTER_COLUMN", "INVALID_FILTER_VALUE", "INVALID_FILTER_OPERATOR");
            provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    private static (Mock<IDataTableRepository> Repository, Mock<IGridDataProviderRegistry> Registry) ViewMocks()
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Def()));
        return (repository, registry);
    }

    private static SaveDataTableViewRequestDto SaveView(string configurationJson) =>
        new()
        {
            Name = "Nested view",
            Configuration = JsonSerializer.Deserialize<DataTableViewConfigurationDto>(configurationJson, Web)
        };

    [Fact]
    public async Task ViewHandler_PersistsValidNestedGroupAndRejectsInvalidOnes()
    {
        var (repository, registry) = ViewMocks();
        DataTableViewConfigurationDto? captured = null;
        repository.Setup(x => x.CreateUserViewAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(),
                It.IsAny<DataTableViewConfigurationDto>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Callback<int, string, string, string?, DataTableViewConfigurationDto, bool, bool, CancellationToken>(
                (_, _, _, _, config, _, _, _) => captured = config)
            .ReturnsAsync(Result<DataTableViewDto>.Success(new DataTableViewDto(
                1, "WeatherForecasts", "Nested view", null,
                new DataTableViewConfigurationDto(), false, false, true, null, null)));
        var handler = new CreateDataTableViewCommandHandler(repository.Object, registry.Object);

        var validJson = """
            {"schemaVersion":1,
             "filters":[{"id":"Summary","operator":"contains","value":"day"}],
             "filterGroup":{"operator":"or","filters":[{"id":"Summary","operator":"contains","value":"sun"}],
               "groups":[{"operator":"and","filters":[{"id":"TemperatureC","operator":"greaterThan","value":25}]}]}}
            """;
        var result = await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, SaveView(validJson)), Token);
        result.ShouldSucceed();
        captured.Should().NotBeNull();
        using (var doc = JsonDocument.Parse(JsonSerializer.Serialize(captured, Web)))
        {
            doc.RootElement.GetProperty("filterGroup").GetProperty("groups")[0].GetProperty("operator").GetString().Should().Be("and");
            doc.RootElement.GetProperty("filterGroup").GetProperty("filters")[0].GetProperty("value").GetString().Should().Be("sun");
        }

        var invalidConfigs = new[]
        {
            """{"schemaVersion":1,"filterGroup":{"operator":"and"}}""",
            """{"schemaVersion":1,"filterGroup":{"operator":"xor","filters":[{"id":"Summary","operator":"isEmpty"}]}}""",
            """{"schemaVersion":1,"filterGroup":{"operator":"and","groups":[null]}}""",
            """{"schemaVersion":1,"filterGroup":{"operator":"and","filters":[{"id":"Missing","operator":"isEmpty"}]}}""",
            """{"schemaVersion":1,"filterGroup":{"operator":"and","groups":[{"operator":"and","groups":[{"operator":"and","groups":[{"operator":"and","groups":[{"operator":"and","filters":[{"id":"Summary","operator":"isEmpty"}]}]}]}]}]}}"""
        };
        foreach (var json in invalidConfigs)
        {
            var invalid = await handler.Handle(new CreateDataTableViewCommand("WeatherForecasts", 7, SaveView(json)), Token);
            invalid.ShouldFail().Error.Code.Should().Be("INVALID_VIEW_CONFIGURATION");
        }
    }

    [Fact]
    public async Task ExportHandler_MalformedGroupIsRejectedBeforePersisting()
    {
        var (repository, registry) = ViewMocks();
        var queue = new Mock<IExportJobQueue>();
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);
        var request = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = Value("[]"),
            FilterGroup = Group("and")
        };
        var result = await handler.Handle(new CreateDataTableExportCommand(7, request), Token);
        result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        repository.Verify(
            x => x.CreateExportRequestAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<ExportRequestPayload>(), It.IsAny<CancellationToken>()),
            Times.Never);
        queue.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ExportJob_ReplaysGroupedPayloadToProviderForPageAndFilteredModes(bool grouped, bool allFiltered)
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        var output = Path.Combine(Path.GetTempPath(), "verifier-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storedJson = grouped
                ? """{"filters":[{"id":"Summary","operator":"contains","value":"wind"}],"filterGroup":{"operator":"or","filters":[{"id":"Summary","operator":"contains","value":"rain"}]}}"""
                : """[{"id":"Summary","operator":"contains","value":"rain"}]""";
            var record = new ExportRequestRecord(
                RequestId: requestId,
                TableKey: "WeatherForecasts",
                Status: "Pending",
                FiltersJson: storedJson,
                Search: null,
                SortingJson: "[]",
                Page: 1,
                PageSize: 20,
                AllFiltered: allFiltered,
                SortColumn: null,
                SortDirection: null,
                FileName: null,
                FilePath: null,
                ErrorMessage: null,
                CreatedAt: null,
                CompletedAt: null);
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(record));
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Def()));
            repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<bool>.Success(true));
            repository.Setup(x => x.CompleteExportRequestAsync(
                    requestId, It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success());

            DataTableQueryRequestDto? received = null;
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
                .Callback<DataTableQueryRequestDto, DataTableDefinitionDto, CancellationToken>((request, _, _) => received = request)
                .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                    PaginatedResponse<Dictionary<string, object>>.Create(
                        [new Dictionary<string, object> { ["Id"] = 1, ["Date"] = DBNull.Value, ["Summary"] = "r" }],
                        1, 20, 1)));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

            var job = new DataTableExportJob(
                repository.Object,
                registry.Object,
                new ExportFileStorage(
                    Options.Create(new DataTableExportOptions { OutputDirectory = output }),
                    new RecordingLogger<ExportFileStorage>()),
                new RecordingLogger<DataTableExportJob>());
            await job.ExecuteAsync(requestId, 7, TestContext.Current.CancellationToken);

            received.Should().NotBeNull();
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(received, Web));
            doc.RootElement.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be(grouped ? "wind" : "rain");
            if (grouped)
            {
                doc.RootElement.GetProperty("filterGroup").GetProperty("operator").GetString().Should().Be("or");
                doc.RootElement.GetProperty("filterGroup").GetProperty("filters")[0].GetProperty("value").GetString().Should().Be("rain");
            }
            else
            {
                doc.RootElement.TryGetProperty("filterGroup", out _).Should().BeFalse();
            }
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }
}


