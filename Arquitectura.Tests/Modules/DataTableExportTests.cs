using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.Abstractions.Jobs;
using BuildingBlocks.Abstractions.Mediator;
using BuildingBlocks.Abstractions.Pagination;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Infrastructure.Persistence;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Modules;

public class DataTableExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonElement Value(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static DataTableColumnDefinitionDto Column(
        string key,
        string title,
        string dataType,
        int order,
        bool sortable,
        bool filterable,
        string[] operators) =>
        new(
            Key: key,
            Title: title,
            Description: null,
            DataType: dataType,
            Renderer: null,
            Format: null,
            DefaultVisible: true,
            Order: order,
            Width: null,
            MinWidth: null,
            MaxWidth: null,
            Alignment: null,
            Sortable: sortable,
            Filterable: filterable,
            Searchable: false,
            Resizable: true,
            Reorderable: true,
            Pinnable: true,
            AlwaysVisible: false,
            FilterType: null,
            AllowedOperators: [.. operators],
            DefaultValue: null,
            Metadata: null);

    private static DataTableDefinitionDto Definition(bool export = true) =>
        new(
            TableKey: "WeatherForecasts",
            Title: "Pronósticos",
            Description: null,
            DefinitionVersion: 1,
            DefaultPageSize: 20,
            MaxPageSize: 100,
            DefaultDensity: "comfortable",
            Capabilities: new DataTableCapabilitiesDto(true, true, true, true, true, true, export),
            Columns:
            [
                Column("Id", "ID", "integer", 1, true, false, ["equals"]),
                Column("Date", "Fecha", "date", 2, true, true, ["equals", "before", "after", "between", "isToday", "isThisMonth"]),
                Column("Summary", "Resumen", "string", 3, true, true, ["equals", "contains", "in", "isEmpty"])
            ]);

    private static ExportRequestRecord Record(
        Guid requestId,
        bool allFiltered = false,
        int? page = 1,
        int? pageSize = 2,
        string status = "Pending") =>
        new(
            RequestId: requestId,
            TableKey: "WeatherForecasts",
            Status: status,
            FiltersJson: "[]",
            Search: null,
            SortingJson: "[]",
            Page: page,
            PageSize: pageSize,
            AllFiltered: allFiltered,
            SortColumn: null,
            SortDirection: null,
            FileName: null,
            FilePath: null,
            ErrorMessage: null,
            CreatedAt: null,
            CompletedAt: null);

    private static ExportFileStorage LocalStorage(string outputDirectory) =>
        new(
            Options.Create(new DataTableExportOptions { OutputDirectory = outputDirectory }),
            new RecordingLogger<ExportFileStorage>());

    private static (Mock<IDataTableRepository> Repository, Mock<IGridDataProviderRegistry> Registry, Mock<IExportJobQueue> Queue)
        ExportMocks(bool export = true)
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("WeatherForecasts")).Returns(true);

        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition(export)));

        return (repository, registry, new Mock<IExportJobQueue>());
    }

    [Fact]
    public async Task LegacyExportRequest_IsTranslatedToCanonicalPayload()
    {
        var (repository, registry, queue) = ExportMocks();
        var requestId = Guid.NewGuid();
        ExportRequestPayload? captured = null;
        repository.Setup(x => x.CreateExportRequestAsync(
                7,
                "WeatherForecasts",
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()))
            .Callback<int, string, ExportRequestPayload, CancellationToken>((_, _, payload, _) => captured = payload)
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(new DataTableExportResponseDto
            {
                RequestId = requestId,
                Message = "Export started"
            }));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(
                7,
                new DataTableExportRequestDto
                {
                    TableKey = "WeatherForecasts",
                    Filters = Value("{\"Summary\":\"Warm\"}"),
                    SortColumn = "Date",
                    SortDirection = "desc"
                }),
            Token);

        result.ShouldSucceed().RequestId.Should().Be(requestId);
        captured.Should().NotBeNull();
        captured!.AllFiltered.Should().BeTrue();
        captured.Format.Should().Be(DataTableExportFormats.Csv);
        captured.Page.Should().Be(1);
        captured.PageSize.Should().Be(20);
        captured.Search.Should().BeNull();
        captured.SortingJson.Should().Contain("\"id\":\"Date\"").And.Contain("\"desc\":true");
        captured.FiltersJson.Should().Contain("\"id\":\"Summary\"")
            .And.Contain("\"operator\":\"contains\"")
            .And.Contain("\"value\":\"Warm\"");
        queue.Verify(x => x.Enqueue(requestId, 7), Times.Once);
    }

    [Theory]
    [InlineData(true, "[11,42]", null)]
    [InlineData(false, "[11,42]", "INVALID_FILTER_COLUMN")]
    [InlineData(true, "[\"11\"]", "INVALID_FILTER_VALUE")]
    [InlineData(true, "[]", "INVALID_FILTER_VALUE")]
    [InlineData(true, "too-many", "INVALID_FILTER_VALUE")]
    public async Task SelectedExport_UsesNormalFilterValidationAndKeepsExistingCriteria(
        bool supported, string ids, string? errorCode)
    {
        var (repository, registry, queue) = ExportMocks();
        var definition = Definition();
        if (supported)
        {
            definition.Columns[0] = definition.Columns[0] with
            {
                Filterable = true, AllowedOperators = ["equals", "in"],
                Metadata = Value("""{"selectedExportKey":true}""")
            };
        }
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));

        var id = Guid.NewGuid();
        ExportRequestPayload? payload = null;
        repository.Setup(x => x.CreateExportRequestAsync(7, "WeatherForecasts", It.IsAny<ExportRequestPayload>(), It.IsAny<CancellationToken>()))
            .Callback<int, string, ExportRequestPayload, CancellationToken>((_, _, value, _) => payload = value)
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(new DataTableExportResponseDto { RequestId = id }));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);
        if (ids == "too-many") ids = JsonSerializer.Serialize(Enumerable.Range(1, 101));
        var request = JsonSerializer.Deserialize<DataTableExportRequestDto>(
            $$$"""
            {"tableKey":"WeatherForecasts","format":"xlsx","page":1,"pageSize":20,
             "search":"sun","sorting":[],"allFiltered":true,
             "filters":[{"id":"Id","operator":"equals","value":42},{"id":"Id","operator":"in","value":{{{ids}}} }],
             "filterGroup":{"operator":"or","filters":[{"id":"Summary","operator":"contains","value":"rain"}],"groups":[]}}
            """, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var result = await handler.Handle(new CreateDataTableExportCommand(7, request), Token);
        if (errorCode is not null)
        {
            result.ShouldFail().Error.Code.Should().Be(errorCode);
            payload.Should().BeNull();
            queue.Verify(x => x.Enqueue(It.IsAny<Guid>(), It.IsAny<int>()), Times.Never);
            return;
        }

        result.ShouldSucceed().RequestId.Should().Be(id);
        payload.Should().NotBeNull();
        payload!.Format.Should().Be("xlsx");
        payload.Search.Should().Be("sun");
        payload.AllFiltered.Should().BeTrue();
        var persisted = Value(payload.FiltersJson);
        persisted.GetProperty("filters")[0].GetProperty("value").GetInt32().Should().Be(42);
        persisted.GetProperty("filters")[1].GetProperty("value").EnumerateArray().Select(value => value.GetInt32()).Should().Equal(11, 42);
        persisted.GetProperty("filterGroup").GetProperty("operator").GetString().Should().Be("or");
        queue.Verify(x => x.Enqueue(id, 7), Times.Once);
    }

    [Theory]
    [InlineData(false, false, "csv")]
    [InlineData(true, false, "csv")]
    [InlineData(false, true, "csv")]
    [InlineData(true, true, "csv")]
    [InlineData(false, false, "xlsx")]
    [InlineData(true, true, "xlsx")]
    public async Task NewExportRequest_PassesQueryShapeThrough(bool nested, bool allFiltered, string format)
    {
        var (repository, registry, queue) = ExportMocks();
        var requestId = Guid.NewGuid();
        ExportRequestPayload? captured = null;
        repository.Setup(x => x.CreateExportRequestAsync(
                7,
                "WeatherForecasts",
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()))
            .Callback<int, string, ExportRequestPayload, CancellationToken>((_, _, payload, _) => captured = payload)
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(new DataTableExportResponseDto
            {
                RequestId = requestId,
                Message = "Export started"
            }));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var group = nested
            ? ""","filterGroup":{"operator":"or","filters":[{"id":"Summary","operator":"contains","value":"rain"}]}"""
            : "";
        var request = JsonSerializer.Deserialize<DataTableExportRequestDto>(
            $$"""
                {"tableKey":"WeatherForecasts","format":"{{format}}","page":2,"pageSize":10,"search":"sun",
                 "sorting":[{"id":"Date","desc":true}],"allFiltered":{{(allFiltered ? "true" : "false")}},
                 "filters":[{"id":"Summary","operator":"contains","value":"sun"}]{{group}}}
                """,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var result = await handler.Handle(new CreateDataTableExportCommand(7, request), Token);

        result.ShouldSucceed();
        captured.Should().NotBeNull();
        captured!.Page.Should().Be(2);
        captured.Format.Should().Be(format);
        captured.PageSize.Should().Be(10);
        captured.Search.Should().Be("sun");
        captured.AllFiltered.Should().Be(allFiltered);
        captured.SortingJson.Should().Contain("\"id\":\"Date\"").And.Contain("\"desc\":true");
        captured.FiltersJson.Should().Contain("\"operator\":\"contains\"").And.Contain("\"value\":\"sun\"");
        var stored = Value(captured.FiltersJson);
        if (nested)
        {
            stored.GetProperty("filterGroup").GetProperty("operator").GetString().Should().Be("or");
            stored.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be("sun");
        }
        else
        {
            stored.ValueKind.Should().Be(JsonValueKind.Array);
        }
        queue.Verify(x => x.Enqueue(requestId, 7), Times.Once);
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("unsupported")]
    public async Task ExportRequest_WhenExportDisabled_ReturnsExportNotSupported(string format)
    {
        var (repository, registry, queue) = ExportMocks(export: false);
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts", Format = format }),
            Token);

        var error = result.ShouldFail();
        error.Error.Code.Should().Be("EXPORT_NOT_SUPPORTED");
        error.Error.Type.Should().Be(ErrorType.Validation);
        ResultStatus.Map(error.Error).Should().Be(400);
        repository.Verify(
            x => x.CreateExportRequestAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportRequest_UnregisteredTable_ReturnsNotFoundWithoutRepository()
    {
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.IsRegistered("Users")).Returns(false);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "Users" }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
        repository.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportRequest_MissingOrEmptyDefinition_ReturnsNotFound()
    {
        var (repository, registry, queue) = ExportMocks();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound("WeatherForecasts")));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var missing = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);
        missing.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");

        var (emptyRepository, emptyRegistry, emptyQueue) = ExportMocks();
        emptyRepository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition() with { Columns = [] }));
        var emptyHandler = new CreateDataTableExportCommandHandler(emptyRepository.Object, emptyRegistry.Object, emptyQueue.Object);
        var empty = await emptyHandler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);
        empty.ShouldFail().Error.Code.Should().Be("TABLE_NOT_FOUND");
    }

    [Fact]
    public async Task ExportRequest_InvalidRequests_ReturnExpectedValidationErrors()
    {
        var (repository, registry, queue) = ExportMocks();
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var nullRequest = await handler.Handle(new CreateDataTableExportCommand(7, null!), Token);
        nullRequest.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");

        var pageSize = await handler.Handle(
            new CreateDataTableExportCommand(
                7,
                new DataTableExportRequestDto
                {
                    TableKey = "WeatherForecasts",
                    Page = 1,
                    PageSize = 101,
                    Sorting = [],
                    Filters = Value("[]")
                }),
            Token);
        pageSize.ShouldFail().Error.Code.Should().Be("PAGE_SIZE_OUT_OF_RANGE");

        var sort = await handler.Handle(
            new CreateDataTableExportCommand(
                7,
                new DataTableExportRequestDto { TableKey = "WeatherForecasts", SortColumn = "Missing" }),
            Token);
        sort.ShouldFail().Error.Code.Should().Be("INVALID_SORT_COLUMN");

        var filter = await handler.Handle(
            new CreateDataTableExportCommand(
                7,
                new DataTableExportRequestDto
                {
                    TableKey = "WeatherForecasts",
                    Filters = Value("{\"Missing\":\"x\"}")
                }),
            Token);
        filter.ShouldFail().Error.Code.Should().Be("INVALID_FILTER_COLUMN");

        var badShape = await handler.Handle(
            new CreateDataTableExportCommand(
                7,
                new DataTableExportRequestDto { TableKey = "WeatherForecasts", Page = 1, Filters = Value("\"bad\"") }),
            Token);
        badShape.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");

        repository.Verify(
            x => x.CreateExportRequestAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportHandler_RejectsGridInvalidShapeAndBounds()
    {
        var (repository, registry, queue) = ExportMocks();
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var oversizedSearch = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Search = new string('a', DataTableLimits.MaxSearchLength + 1),
            Sorting = [],
            Filters = Value("[]")
        };
        var tooManyFiltersJson = "[" + string.Join(",", Enumerable.Repeat(
            "{\"id\":\"Summary\",\"operator\":\"contains\",\"value\":\"x\"}",
            DataTableLimits.MaxFilters + 1)) + "]";
        var tooManyFilters = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = Value(tooManyFiltersJson)
        };
        var tooManySorting = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = [.. Enumerable.Range(0, DataTableLimits.MaxSorting + 1)
                .Select(index => new DataTableSortDto { Id = "Date", Desc = index % 2 == 0 })],
            Filters = Value("[]")
        };
        var missingSorting = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = null,
            Filters = Value("[]")
        };
        var missingFilters = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = null
        };

        foreach (var request in new[] { oversizedSearch, tooManyFilters, tooManySorting, missingSorting, missingFilters })
        {
            var result = await handler.Handle(new CreateDataTableExportCommand(7, request), Token);
            result.ShouldFail().Error.Code.Should().Be("INVALID_TABLE_REQUEST");
        }

        repository.Verify(
            x => x.CreateExportRequestAsync(
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public void ExportShapeValidator_RejectsInputsRejectedByGridDataValidator()
    {
        var validator = new CreateDataTableExportCommandValidator();

        var oversizedSearch = new DataTableExportRequestDto
        {
            Page = 1,
            PageSize = 20,
            Search = new string('a', DataTableLimits.MaxSearchLength + 1),
            Sorting = [],
            Filters = Value("[]")
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, oversizedSearch))
            .ShouldHaveValidationErrorFor(x => x.Request.Search)
            .WithMessage($"Search must be at most {DataTableLimits.MaxSearchLength} characters");

        var tooManyFiltersJson = "[" + string.Join(",", Enumerable.Repeat(
            "{\"id\":\"Summary\",\"operator\":\"contains\",\"value\":\"x\"}",
            DataTableLimits.MaxFilters + 1)) + "]";
        var tooManyFilters = new DataTableExportRequestDto
        {
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = Value(tooManyFiltersJson)
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, tooManyFilters))
            .ShouldHaveValidationErrorFor(x => x.Request.Filters)
            .WithMessage($"At most {DataTableLimits.MaxFilters} filters are allowed");

        var tooManySorting = new DataTableExportRequestDto
        {
            Page = 1,
            PageSize = 20,
            Sorting = [.. Enumerable.Range(0, DataTableLimits.MaxSorting + 1)
                .Select(index => new DataTableSortDto { Id = "Date", Desc = index % 2 == 0 })],
            Filters = Value("[]")
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, tooManySorting))
            .ShouldHaveValidationErrorFor(x => x.Request.Sorting)
            .WithMessage($"At most {DataTableLimits.MaxSorting} sort entries are allowed");

        var nullSorting = new DataTableExportRequestDto
        {
            Page = 1,
            PageSize = 20,
            Sorting = null,
            Filters = Value("[]")
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, nullSorting))
            .ShouldHaveValidationErrorFor(x => x.Request.Sorting)
            .WithMessage("Sorting cannot be null");

        var nullFilters = new DataTableExportRequestDto
        {
            Page = 1,
            PageSize = 20,
            Sorting = [],
            Filters = null
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, nullFilters))
            .ShouldHaveValidationErrorFor(x => x.Request.Filters)
            .WithMessage("Filters cannot be null");

        var legacy = new DataTableExportRequestDto
        {
            TableKey = "WeatherForecasts",
            Filters = Value("{\"Summary\":\"Warm\"}"),
            SortColumn = "Date",
            SortDirection = "desc"
        };
        validator.TestValidate(new CreateDataTableExportCommand(7, legacy))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ExportRequest_CreateFailure_DoesNotEnqueue()
    {
        var (repository, registry, queue) = ExportMocks();
        repository.Setup(x => x.CreateExportRequestAsync(
                7,
                "WeatherForecasts",
                It.IsAny<ExportRequestPayload>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportResponseDto>.Failure(DataTableErrors.ExportError()));
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);

        result.ShouldFail().Error.Code.Should().Be("EXPORT_ERROR");
        queue.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportRequest_QueueFailure_ReturnsDurableIdAndRecoveryDispatchesAgain()
    {
        var (repository, registry, queue) = ExportMocks();
        var requestId = Guid.NewGuid();
        repository.Setup(x => x.CreateExportRequestAsync(
                7, "WeatherForecasts", It.IsAny<ExportRequestPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportResponseDto>.Success(new DataTableExportResponseDto
            {
                RequestId = requestId,
                Message = "Export started"
            }));
        var enqueueCount = 0;
        queue.Setup(x => x.Enqueue(requestId, 7)).Callback(() =>
        {
            if (++enqueueCount == 1) throw new InvalidOperationException("Queue unavailable");
        });
        var handler = new CreateDataTableExportCommandHandler(repository.Object, registry.Object, queue.Object);

        var result = await handler.Handle(
            new CreateDataTableExportCommand(7, new DataTableExportRequestDto { TableKey = "WeatherForecasts" }),
            Token);

        result.ShouldSucceed().RequestId.Should().Be(requestId);
        repository.Setup(x => x.GetExportDispatchBatchAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<List<ExportDispatch>>.Success([new(requestId, 7)]));
        var services = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton(queue.Object)
            .AddSingleton(LocalStorage(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        await using var provider = services.BuildServiceProvider();
        using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
            new RecordingLogger<ExportRecoveryService>());
        (await recovery.RecoverAsync(Token)).ShouldSucceed();
        queue.Verify(x => x.Enqueue(requestId, 7), Times.Exactly(2));
    }

    [Fact]
    public async Task ExportStatus_ReturnsOwnerStatusAndErrors()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Completed") with
            {
                FileName = "WeatherForecasts.csv",
                FilePath = "/tmp/WeatherForecasts.csv"
            }));
        var handler = new GetDataTableExportStatusQueryHandler(repository.Object);

        var result = await handler.Handle(new GetDataTableExportStatusQuery(requestId, 7), Token);

        var status = result.ShouldSucceed();
        status.RequestId.Should().Be(requestId);
        status.Status.Should().Be("Completed");
        status.FileName.Should().Be("WeatherForecasts.csv");
        status.DownloadUrl.Should().Be($"/api/datatable/exports/{requestId}/download");
        status.Error.Should().BeNull();

        repository.Setup(x => x.GetExportRequestAsync(7, Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()));
        var missing = await handler.Handle(new GetDataTableExportStatusQuery(Guid.Empty, 7), Token);
        var error = missing.ShouldFail();
        error.Error.Code.Should().Be("EXPORT_NOT_FOUND");
        ResultStatus.Map(error.Error).Should().Be(404);
    }

    [Fact]
    public async Task ExportStatus_WhenIncompleteOrExpired_HasNoDownloadUrl()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Processing")));
        var handler = new GetDataTableExportStatusQueryHandler(repository.Object);
        (await handler.Handle(new GetDataTableExportStatusQuery(requestId, 7), Token))
            .ShouldSucceed().DownloadUrl.Should().BeNull();

        var expiredId = Guid.NewGuid();
        repository.Setup(x => x.GetExportRequestAsync(7, expiredId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(expiredId, status: "Completed") with
            {
                FileName = "expired.csv",
                FilePath = "/tmp/expired.csv",
                ExpiresAt = DateTime.UtcNow.AddMinutes(-1)
            }));
        (await handler.Handle(new GetDataTableExportStatusQuery(expiredId, 7), Token))
            .ShouldSucceed().DownloadUrl.Should().BeNull();
    }

    [Fact]
    public async Task ExportDownload_HandlerCases()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        var storage = new Mock<IExportFileStorage>();
        var handler = new GetDataTableExportDownloadQueryHandler(repository.Object, storage.Object);

        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Pending")));
        var notReady = await handler.Handle(new GetDataTableExportDownloadQuery(requestId, 7), Token);
        notReady.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_READY");
        ResultStatus.Map(notReady.ShouldFail().Error).Should().Be(409);

        var expiredId = Guid.NewGuid();
        repository.Setup(x => x.GetExportRequestAsync(7, expiredId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(expiredId, status: "Completed") with
            {
                FilePath = "/tmp/expired.csv",
                FileName = "expired.csv",
                ExpiresAt = DateTime.UtcNow.AddMinutes(-1)
            }));
        var expired = await handler.Handle(new GetDataTableExportDownloadQuery(expiredId, 7), Token);
        expired.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");

        var missingFileId = Guid.NewGuid();
        repository.Setup(x => x.GetExportRequestAsync(7, missingFileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(missingFileId, status: "Completed") with
            {
                FilePath = "/tmp/missing.csv",
                FileName = "missing.csv"
            }));
        storage.Setup(x => x.OpenReadAsync("/tmp/missing.csv", "missing.csv", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportDownload>.Failure(DataTableErrors.ExportNotFound()));
        var missingFile = await handler.Handle(new GetDataTableExportDownloadQuery(missingFileId, 7), Token);
        missingFile.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");

        var completedId = Guid.NewGuid();
        repository.Setup(x => x.GetExportRequestAsync(7, completedId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(completedId, status: "Completed") with
            {
                FilePath = "/tmp/WeatherForecasts.csv",
                FileName = "WeatherForecasts.csv"
            }));
        await using var content = new MemoryStream("ID\n1\n"u8.ToArray());
        storage.Setup(x => x.OpenReadAsync("/tmp/WeatherForecasts.csv", "WeatherForecasts.csv", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableExportDownload>.Success(
                new DataTableExportDownload(content, "WeatherForecasts.csv", "text/csv")));
        var download = await handler.Handle(new GetDataTableExportDownloadQuery(completedId, 7), Token);
        var file = download.ShouldSucceed();
        file.FileName.Should().Be("WeatherForecasts.csv");
        file.ContentType.Should().Be("text/csv");
        file.Content.Should().BeSameAs(content);

        repository.Setup(x => x.GetExportRequestAsync(7, Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()));
        var missingRequest = await handler.Handle(new GetDataTableExportDownloadQuery(Guid.Empty, 7), Token);
        missingRequest.ShouldFail().Error.Code.Should().Be("EXPORT_NOT_FOUND");
    }

    [Fact]
    public async Task ExportDownloadValidator_RequiresRequestId()
    {
        var validator = new GetDataTableExportDownloadQueryValidator();
        validator.TestValidate(new GetDataTableExportDownloadQuery(Guid.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.RequestId);
        validator.TestValidate(new GetDataTableExportDownloadQuery(Guid.NewGuid(), 1))
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ExportFileStorage_ValidatesPathAndSanitizesFileName()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var insidePath = Path.Combine(tempDir, "export.csv");
            await File.WriteAllTextAsync(insidePath, "ID\n1\n", Token);
            var outsideDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "outside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outsideDir);
            var outsidePath = Path.Combine(outsideDir, "secret.csv");
            await File.WriteAllTextAsync(outsidePath, "secret", Token);

            var storage = new ExportFileStorage(
                Options.Create(new DataTableExportOptions { OutputDirectory = tempDir }),
                new RecordingLogger<ExportFileStorage>());

            var downloadResult = await storage.OpenReadAsync(insidePath, "bad\u0001name.csv", Token);
            var download = downloadResult.ShouldSucceed();
            download.FileName.Should().Be("badname.csv");
            using (var reader = new StreamReader(download.Content))
            {
                (await reader.ReadToEndAsync(Token)).Should().Contain("ID");
            }
            await download.Content.DisposeAsync();

            (await storage.OpenReadAsync(outsidePath, "secret.csv", Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
            (await storage.OpenReadAsync(Path.Combine(tempDir, "missing.csv"), "missing.csv", Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
            (await storage.OpenReadAsync(null, "missing.csv", Token)).ShouldFail().Code.Should().Be("EXPORT_NOT_FOUND");
            Directory.Delete(outsideDir, recursive: true);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportFileStorage_WritesStreamAndReadsItBack()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = LocalStorage(tempDir);
            var open = await storage.OpenWriteAsync("../bad\u0001name.csv", Token);
            var writer = open.ShouldSucceed();
            try
            {
                await writer.Content.WriteAsync("ID\n1\n"u8.ToArray(), Token);
                File.Exists(Path.Combine(tempDir, "badname.csv")).Should().BeFalse("partial content must not be published");
                var reference = (await writer.CompleteAsync(Token)).ShouldSucceed();
                reference.Should().Be(Path.Combine(tempDir, "badname.csv"));
                File.Exists(reference).Should().BeTrue();

                var download = (await storage.OpenReadAsync(reference, "download.csv", Token)).ShouldSucceed();
                using (var reader = new StreamReader(download.Content))
                {
                    (await reader.ReadToEndAsync(Token)).Should().Be("ID\n1\n");
                }
                await download.Content.DisposeAsync();
            }
            finally
            {
                await writer.DisposeAsync();
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportFileStorage_UnfinishedWrite_DeletesPartialFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "storage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var storage = LocalStorage(tempDir);
            var open = await storage.OpenWriteAsync("partial.csv", Token);
            var writer = open.ShouldSucceed();
            await writer.Content.WriteAsync("partial"u8.ToArray(), Token);
            await writer.DisposeAsync();

            Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportFileStorage_CancelledCompletion_PreservesExistingPublishedFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var finalPath = Path.Combine(tempDir, "export.csv");
            await File.WriteAllTextAsync(finalPath, "previous", Token);
            var storage = LocalStorage(tempDir);
            var writer = (await storage.OpenWriteAsync("export.csv", Token)).ShouldSucceed();
            await using (writer)
            {
                await writer.Content.WriteAsync("partial"u8.ToArray(), Token);
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
                await cancellation.CancelAsync();
                await FluentActions.Awaiting(() => writer.CompleteAsync(cancellation.Token))
                    .Should().ThrowAsync<OperationCanceledException>();
            }

            (await File.ReadAllTextAsync(finalPath, Token)).Should().Be("previous");
            Directory.GetFiles(tempDir).Should().Equal(finalPath);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ExportStatusValidator_RequiresRequestId()
    {
        var validator = new GetDataTableExportStatusQueryValidator();

        validator.TestValidate(new GetDataTableExportStatusQuery(Guid.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.RequestId);
        validator.TestValidate(new GetDataTableExportStatusQuery(Guid.NewGuid(), 1))
            .IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+1+1", "'+1+1")]
    [InlineData("-1+1", "'-1+1")]
    [InlineData("@calc", "'@calc")]
    [InlineData("  =1+1", "'  =1+1")]
    [InlineData("\ttext", "'\ttext")]
    [InlineData("＝1+1", "'＝1+1")]
    [InlineData("plain", "plain")]
    public async Task ExportJob_SelectedPage_WritesCsvAndCompletes(string text, string expectedCsv)
    {
        var requestId = Guid.NewGuid();
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "export-" + Guid.NewGuid().ToString("N"));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        try
        {
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, allFiltered: false, page: 2, pageSize: 2)));
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
            var completions = new List<(string Status, string? FilePath, string? FileName, string? Error)>();
            repository.Setup(x => x.CompleteExportRequestAsync(
                    requestId, It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, _, status, filePath, fileName, error, _) =>
                    completions.Add((status, filePath, fileName, error)))
                .ReturnsAsync(Result.Success());

            DataTableQueryRequestDto? requested = null;
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
                .Callback<DataTableQueryRequestDto, DataTableDefinitionDto, CancellationToken>((request, _, _) => requested = request)
                .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                    PaginatedResponse<Dictionary<string, object>>.Create(
                        [
                            new Dictionary<string, object>
                            {
                                ["Id"] = 1,
                                ["Date"] = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Utc),
                                ["Summary"] = "Warm, \"hot\"",
                                ["__version"] = "0011223344556677"
                            },
                            new Dictionary<string, object>
                            {
                                ["Id"] = -2,
                                ["Date"] = DBNull.Value,
                                ["Summary"] = text
                            }
                        ],
                        2,
                        2,
                        20)));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

            var job = new DataTableExportJob(
                repository.Object,
                registry.Object,
                LocalStorage(tempDir),
                new RecordingLogger<DataTableExportJob>());

            await job.ExecuteAsync(requestId, 7, Token);

            requested.Should().NotBeNull();
            requested!.Page.Should().Be(2);
            requested.PageSize.Should().Be(2);
            requested.GroupBy.Should().BeNull();
            completions[0].Error.Should().BeNull();
            completions.Select(call => call.Status).Should().Equal("Completed");
            var completed = completions[0];
            completed.FileName.Should().Be($"WeatherForecasts-{requestId:N}.csv");
            completed.FilePath.Should().NotBeNull();
            File.Exists(completed.FilePath).Should().BeTrue();
            var lines = File.ReadAllLines(completed.FilePath!);
            lines.Should().Equal(
                "ID,Fecha,Resumen",
                "1,2026-12-20T00:00:00.0000000Z,\"Warm, \"\"hot\"\"\"",
                "-2,," + expectedCsv);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(false, "csv")]
    [InlineData(true, "csv")]
    [InlineData(false, "xlsx")]
    [InlineData(true, "xlsx")]
    public async Task ExportJob_AllFiltered_IteratesPagesAndCompletes(bool nested, string format)
    {
        var requestId = Guid.NewGuid();
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "export-" + Guid.NewGuid().ToString("N"));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        try
        {
            var record = Record(requestId, allFiltered: true, page: 1, pageSize: 2) with { Format = format };
            if (nested)
            {
                record = record with
                {
                    FiltersJson = """{"filters":[],"filterGroup":{"operator":"or","filters":[{"id":"Summary","operator":"contains","value":"rain"}]}}"""
                };
            }
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(record));
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
            string? completedPath = null;
            repository.Setup(x => x.CompleteExportRequestAsync(
                    requestId, It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, _, status, filePath, _, _, _) =>
                {
                    if (status == "Completed")
                    {
                        completedPath = filePath;
                    }
                })
                .ReturnsAsync(Result.Success());

            var pages = new List<DataTableQueryRequestDto>();
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
                .Callback<DataTableQueryRequestDto, DataTableDefinitionDto, CancellationToken>((request, _, _) => pages.Add(request))
                .ReturnsAsync((DataTableQueryRequestDto request, DataTableDefinitionDto _, CancellationToken ct) =>
                    Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                        PaginatedResponse<Dictionary<string, object>>.Create(
                            [new Dictionary<string, object> { ["Id"] = request.Page, ["Date"] = DBNull.Value, ["Summary"] = $"row{request.Page}" }],
                            request.Page,
                            request.PageSize,
                            200)));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

            var job = new DataTableExportJob(
                repository.Object,
                registry.Object,
                LocalStorage(tempDir),
                new RecordingLogger<DataTableExportJob>());

            await job.ExecuteAsync(requestId, 7, Token);

            pages.Should().HaveCount(2);
            pages.Select(page => page.Page).Should().Equal(1, 2);
            pages.Select(page => page.PageSize).Should().AllBeEquivalentTo(100);
            foreach (var page in pages)
            {
                page.GroupBy.Should().BeNull();
                var json = JsonSerializer.SerializeToElement(page, new JsonSerializerOptions(JsonSerializerDefaults.Web));
                json.TryGetProperty("filterGroup", out var filterGroup).Should().Be(nested);
                if (nested)
                {
                    filterGroup.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be("rain");
                }
            }
            completedPath.Should().NotBeNull();
            if (format == "csv")
                File.ReadAllLines(completedPath!).Should().Equal("ID,Fecha,Resumen", "1,,row1", "2,,row2");
            else
            {
                using var zip = ZipFile.OpenRead(completedPath!);
                var sheet = ReadWorkbookXml(zip, "xl/worksheets/sheet1.xml");
                var ns = sheet.Root!.Name.Namespace;
                sheet.Descendants(ns + "row").Should().HaveCount(3);
                sheet.Descendants(ns + "t").Select(cell => cell.Value).Should().Equal("ID", "Fecha", "Resumen", "row1", "row2");
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private static XDocument ReadWorkbookXml(ZipArchive zip, string path)
    {
        using var entry = zip.GetEntry(path)!.Open();
        return XDocument.Load(entry, LoadOptions.PreserveWhitespace);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportJob_XlsxWritesTypedCellsAndSafeTextOrRejectsOversizedCell(bool oversized)
    {
        var requestId = Guid.NewGuid();
        var directory = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N"));
        var record = Record(requestId, page: 2, pageSize: 2) with { Format = "xlsx" };
        var definition = Definition() with
        {
            Columns =
            [
                .. Definition().Columns,
                Column("Amount", "Amount", "decimal", 4, true, true, []),
                Column("Enabled", "Enabled", "boolean", 5, true, true, []),
                Column("Precise", "Precise", "decimal", 6, true, true, []),
                Column("Datetime", "Datetime", "datetime", 7, true, true, [])
            ]
        };
        var formulaText = "  =1+1 & <value> ";
        var precise = 123456789012345.6789m;
        var date = new DateTime(2026, 12, 20);
        var timestamp = new DateTimeOffset(2026, 12, 20, 12, 30, 0, TimeSpan.FromHours(1));
        var (repository, registry, _) = ExportMocks();
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(record));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var provider = new Mock<IGridDataProvider>();
        provider.Setup(x => x.ExecuteAsync(It.Is<DataTableQueryRequestDto>(q => q.Page == 2 && q.PageSize == 2),
                It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create(
                    [
                        new Dictionary<string, object>
                        {
                            ["Id"] = -42, ["Date"] = date, ["Summary"] = oversized ? new string('x', 32_768) : formulaText,
                            ["Amount"] = 1234.56m, ["Enabled"] = true, ["Precise"] = precise, ["Datetime"] = timestamp,
                            ["__version"] = "0011223344556677"
                        },
                        new Dictionary<string, object>
                        {
                            ["Id"] = 1234567890123456L, ["Date"] = DBNull.Value, ["Summary"] = "control\u0001\r_x0001_ 😀",
                            ["Amount"] = -12.25d, ["Enabled"] = false, ["Precise"] = 0.12345678901234567d
                        }
                    ], 2, 2, 4)));
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), It.IsAny<string>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());

        var name = $"WeatherForecasts-{requestId:N}.xlsx";
        var path = Path.Combine(directory, name);
        var storage = LocalStorage(directory);
        var job = new DataTableExportJob(repository.Object, registry.Object, storage, new RecordingLogger<DataTableExportJob>());
        try
        {
            if (oversized)
            {
                await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                    .Should().ThrowAsync<InvalidOperationException>();
                repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
                    DataTableErrors.ExportLimitExceeded().Message, It.IsAny<CancellationToken>()), Times.Once);
                Directory.GetFiles(directory).Should().BeEmpty();
                return;
            }

            await job.ExecuteAsync(requestId, 7, Token);
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Completed", path, name, null,
                It.IsAny<CancellationToken>()), Times.Once);
            var download = (await storage.OpenReadAsync(path, name, Token)).ShouldSucceed();
            download.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            download.FileName.Should().Be(name);
            await using (download.Content)
            using (var zip = new ZipArchive(download.Content, ZipArchiveMode.Read, leaveOpen: true))
            {
                var sheet = ReadWorkbookXml(zip, "xl/worksheets/sheet1.xml");
                var ns = sheet.Root!.Name.Namespace;
                sheet.Descendants(ns + "row").Should().HaveCount(3);
                sheet.Descendants(ns + "f").Should().BeEmpty();
                sheet.ToString().Should().NotContain("0011223344556677").And.NotContain("__version");
                XElement CellAt(string reference) => sheet.Descendants(ns + "c").Single(cell => (string?)cell.Attribute("r") == reference);
                string? Text(string reference) => CellAt(reference).Descendants(ns + "t").SingleOrDefault()?.Value;
                string? ValueAt(string reference) => CellAt(reference).Element(ns + "v")?.Value;
                Text("A1").Should().Be("ID");
                ValueAt("A2").Should().Be("-42");
                double.Parse(ValueAt("B2")!, CultureInfo.InvariantCulture).Should().Be(date.ToOADate());
                CellAt("B2").Attribute("s").Should().NotBeNull();
                Text("C2").Should().Be(formulaText);
                ((string?)CellAt("C2").Attribute("t")).Should().Be("inlineStr");
                ValueAt("D2").Should().Be("1234.56");
                ValueAt("E2").Should().Be("1");
                ((string?)CellAt("E2").Attribute("t")).Should().Be("b");
                Text("F2").Should().Be(precise.ToString(CultureInfo.InvariantCulture));
                Text("G2").Should().Be(timestamp.ToString("O", CultureInfo.InvariantCulture));
                Text("A3").Should().Be("1234567890123456");
                Text("C3").Should().Be("control_x0001__x000D__x005F_x0001_ 😀");
                ValueAt("D3").Should().Be("-12.25");
                ValueAt("E3").Should().Be("0");
                Text("F3").Should().Be(0.12345678901234567d.ToString(CultureInfo.InvariantCulture));
                var styles = ReadWorkbookXml(zip, "xl/styles.xml");
                styles.Descendants(ns + "numFmt").Select(x => (string?)x.Attribute("formatCode")).Should().Contain("yyyy-mm-dd");
            }
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportJob_StorageWriteFailure_MarksRequestFailedWithoutProvider()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        var storage = new Mock<IExportFileStorage>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId)));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        var completions = new List<(string Status, string? Error)>();
        repository.Setup(x => x.CompleteExportRequestAsync(
                requestId, It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, _, status, _, _, error, _) =>
                completions.Add((status, error)))
            .ReturnsAsync(Result.Success());
        storage.Setup(x => x.OpenWriteAsync($"WeatherForecasts-{requestId:N}.csv", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IExportFileWriter>.Failure(DataTableErrors.ExportFailed()));
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

        var job = new DataTableExportJob(
            repository.Object,
            registry.Object,
            storage.Object,
            new RecordingLogger<DataTableExportJob>());

        await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                .Should().ThrowAsync<InvalidOperationException>();

        completions.Should().Equal(("Failed", "Export failed."));
        provider.Verify(
            x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task ExportJob_ProviderFailure_MarksRequestFailed()
    {
        var requestId = Guid.NewGuid();
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "export-" + Guid.NewGuid().ToString("N"));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        try
        {
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, allFiltered: false)));
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
            var completions = new List<(string Status, string? Error)>();
            repository.Setup(x => x.CompleteExportRequestAsync(
                    requestId, It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, _, status, _, _, error, _) =>
                    completions.Add((status, error)))
                .ReturnsAsync(Result.Success());
            provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Failure(DataTableErrors.DataError()));
            registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);

            var job = new DataTableExportJob(
                repository.Object,
                registry.Object,
                LocalStorage(tempDir),
                new RecordingLogger<DataTableExportJob>());

            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                .Should().ThrowAsync<InvalidOperationException>();

            completions.Should().Equal(("Failed", "Reading the export data failed."));
            Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportJob_DisabledDefinition_MarksRequestFailedWithoutProvider()
    {
        var requestId = Guid.NewGuid();
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "export-" + Guid.NewGuid().ToString("N"));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        var registry = new Mock<IGridDataProviderRegistry>();
        var provider = new Mock<IGridDataProvider>();
        try
        {
            repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId)));
            repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition(export: false)));
            string? failedError = null;
            repository.Setup(x => x.CompleteExportRequestAsync(
                    requestId, It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, _, status, _, _, error, _) =>
                {
                    if (status == "Failed")
                    {
                        failedError = error;
                    }
                })
                .ReturnsAsync(Result.Success());

            var job = new DataTableExportJob(
                repository.Object,
                registry.Object,
                LocalStorage(tempDir),
                new RecordingLogger<DataTableExportJob>());

            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                .Should().ThrowAsync<InvalidOperationException>();

            failedError.Should().Be("Export is not enabled for this table.");
            registry.Verify(x => x.Resolve(It.IsAny<string?>()), Times.Never);
            provider.VerifyNoOtherCalls();
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task ExportJob_RepositoryLookupFailure_IsObservable()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportError()));
        var job = new DataTableExportJob(repository.Object, Mock.Of<IGridDataProviderRegistry>(),
            Mock.Of<IExportFileStorage>(), new RecordingLogger<DataTableExportJob>());
        await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
            .Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task ExportJob_CancelledProvider_ReleasesLeaseAndCleansPartialFile()
    {
        var requestId = Guid.NewGuid();
        var tempDir = Path.Combine(Path.GetTempPath(), "opencode-tests", "export-" + Guid.NewGuid().ToString("N"));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId)));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Pending", null, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Success());
        var provider = new Mock<IGridDataProvider>();
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .Callback(() => cancellation.Cancel())
            .ThrowsAsync(new OperationCanceledException(cancellation.Token));
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var job = new DataTableExportJob(repository.Object, registry.Object,
            LocalStorage(tempDir), new RecordingLogger<DataTableExportJob>());
        try
        {
            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, cancellation.Token))
                .Should().ThrowAsync<OperationCanceledException>();
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed",
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Pending",
                null, null, null, It.IsAny<CancellationToken>()), Times.Once);
            Directory.GetFiles(tempDir).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public async Task ExportJob_AllFilteredOverRowBudgetFailsBeforePublishing(string format)
    {
        var requestId = Guid.NewGuid();
        var directory = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N"));
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, allFiltered: true) with { Format = format }));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
            DataTableErrors.ExportLimitExceeded().Message, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var provider = new Mock<IGridDataProvider>();
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(),
            It.IsAny<CancellationToken>())).ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create([], 1, 100, 100_001)));
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var job = new DataTableExportJob(repository.Object, registry.Object, LocalStorage(directory),
            new RecordingLogger<DataTableExportJob>());
        try
        {
            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                .Should().ThrowAsync<InvalidOperationException>();
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
                DataTableErrors.ExportLimitExceeded().Message, It.IsAny<CancellationToken>()), Times.Once);
            Directory.GetFiles(directory).Should().BeEmpty();
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportJob_DuplicateDispatch_DoesNotOpenStorageOrProvider()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Processing")));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(false));
        var registry = new Mock<IGridDataProviderRegistry>();
        var storage = new Mock<IExportFileStorage>();
        var job = new DataTableExportJob(repository.Object, registry.Object, storage.Object,
            new RecordingLogger<DataTableExportJob>());

        await job.ExecuteAsync(requestId, 7, Token);

        registry.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ExportJob_RestartAfterPublicationCompletesWithoutRereadingProvider()
    {
        var requestId = Guid.NewGuid();
        var directory = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N"));
        var name = $"WeatherForecasts-{requestId:N}.csv";
        var path = Path.Combine(directory, name);
        var storage = LocalStorage(directory);
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Processing")));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Completed", path, name, null,
            It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var provider = new Mock<IGridDataProvider>();
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var job = new DataTableExportJob(repository.Object, registry.Object, storage, new RecordingLogger<DataTableExportJob>());
        try
        {
            var writer = (await storage.OpenWriteAsync(name, Token)).ShouldSucceed();
            await using (writer)
            {
                await writer.Content.WriteAsync("already published"u8.ToArray(), Token);
                (await writer.CompleteAsync(Token)).ShouldSucceed();
            }

            await job.ExecuteAsync(requestId, 7, Token);

            provider.VerifyNoOtherCalls();
            repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Completed", path, name, null,
                It.IsAny<CancellationToken>()), Times.Once);
            Directory.GetFiles(directory).Should().Equal(path);
            (await File.ReadAllTextAsync(path, Token)).Should().Be("already published");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public async Task ExportFileStorage_DuplicatePublicationAndExpiryAreSafe(string format)
    {
        var directory = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N"));
        var name = $"WeatherForecasts-{Guid.NewGuid():N}.{format}";
        var storage = LocalStorage(directory);
        try
        {
            var first = (await storage.OpenWriteAsync(name, Token)).ShouldSucceed();
            await using (first)
            {
                await first.Content.WriteAsync("first"u8.ToArray(), Token);
                (await first.CompleteAsync(Token)).ShouldSucceed();
            }
            var second = (await storage.OpenWriteAsync(name, Token)).ShouldSucceed();
            await using (second)
            {
                await second.Content.WriteAsync("duplicate"u8.ToArray(), Token);
                (await second.CompleteAsync(Token)).ShouldSucceed();
            }
            var path = Path.Combine(directory, name);
            (await File.ReadAllTextAsync(path, Token)).Should().Be("first");
            Directory.GetFiles(directory).Should().Equal(path);
            var partial = path + "." + Guid.NewGuid().ToString("N") + ".part";
            await File.WriteAllTextAsync(partial, "abandoned", Token);
            File.SetLastWriteTimeUtc(partial, DateTime.UtcNow.AddHours(-2));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-26));
            var unrelated = Path.Combine(directory, "unrelated.csv");
            await File.WriteAllTextAsync(unrelated, "keep", Token);
            storage.CleanupExpiredFiles(DateTime.UtcNow);
            Directory.GetFiles(directory).Should().Equal(unrelated);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExportRecovery_FailedOrNullReservation_PreservesFilesAndNextPassRecovers(bool nullSuccess)
    {
        var originalError = DataTableErrors.ExportTimeout();
        var reservation = nullSuccess
            ? Result<List<ExportDispatch>>.Success(null!)
            : Result<List<ExportDispatch>>.Failure(originalError);
        var dispatch = new ExportDispatch(Guid.NewGuid(), 7);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        repository.SetupSequence(x => x.GetExportDispatchBatchAsync(Token))
            .ReturnsAsync(reservation)
            .ReturnsAsync(Result<List<ExportDispatch>>.Success([dispatch]));
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        queue.Setup(x => x.Enqueue(dispatch.RequestId, dispatch.UserId));
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var expired = Path.Combine(directory, $"WeatherForecasts-{dispatch.RequestId:N}.csv");
        try
        {
            await File.WriteAllTextAsync(expired, "expired", Token);
            File.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddHours(-26));
            var services = new ServiceCollection()
                .AddSingleton(repository.Object)
                .AddSingleton(queue.Object)
                .AddSingleton(LocalStorage(directory));
            await using var provider = services.BuildServiceProvider();
            using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
                new RecordingLogger<ExportRecoveryService>());

            var result = await recovery.RecoverAsync(Token);

            result.ShouldFail().Should().Be(nullSuccess ? DataTableErrors.ExportError() : originalError);
            queue.VerifyNoOtherCalls();
            File.Exists(expired).Should().BeTrue();

            (await recovery.RecoverAsync(Token)).ShouldSucceed();
            repository.Verify(x => x.GetExportDispatchBatchAsync(Token), Times.Exactly(2));
            queue.Verify(x => x.Enqueue(dispatch.RequestId, dispatch.UserId), Times.Once);
            queue.VerifyNoOtherCalls();
            File.Exists(expired).Should().BeFalse();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("before")]
    [InlineData("claim")]
    [InlineData("dispatch")]
    public async Task ExportRecovery_Cancellation_DoesNotCleanupOrDispatchFurther(string phase)
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var first = new ExportDispatch(Guid.NewGuid(), 7);
        var second = new ExportDispatch(Guid.NewGuid(), 8);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        if (phase == "before")
            caller.Cancel();
        else
            repository.Setup(x => x.GetExportDispatchBatchAsync(caller.Token))
                .ReturnsAsync(() =>
                {
                    if (phase == "claim") caller.Cancel();
                    return Result<List<ExportDispatch>>.Success(phase == "claim" ? [] : [first, second]);
                });
        if (phase == "dispatch")
            queue.Setup(x => x.Enqueue(first.RequestId, first.UserId)).Callback(() => caller.Cancel());

        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var expired = Path.Combine(directory, $"WeatherForecasts-{first.RequestId:N}.csv");
        try
        {
            await File.WriteAllTextAsync(expired, "expired", Token);
            File.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddHours(-26));
            var services = new ServiceCollection()
                .AddSingleton(repository.Object)
                .AddSingleton(queue.Object)
                .AddSingleton(LocalStorage(directory));
            await using var provider = services.BuildServiceProvider();
            using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(),
                new RecordingLogger<ExportRecoveryService>());

            var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => recovery.RecoverAsync(caller.Token));

            cancelled.CancellationToken.Should().Be(caller.Token);
            repository.Verify(x => x.GetExportDispatchBatchAsync(caller.Token),
                phase == "before" ? Times.Never() : Times.Once());
            if (phase == "dispatch")
                queue.Verify(x => x.Enqueue(first.RequestId, first.UserId), Times.Once);
            queue.VerifyNoOtherCalls();
            File.Exists(expired).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportRecovery_OneQueueFailure_DoesNotSkipRemainingReservedRequests()
    {
        var first = new ExportDispatch(Guid.NewGuid(), 7);
        var second = new ExportDispatch(Guid.NewGuid(), 8);
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        repository.SetupSequence(x => x.GetExportDispatchBatchAsync(Token))
            .ReturnsAsync(Result<List<ExportDispatch>>.Success([first, second]))
            .ReturnsAsync(Result<List<ExportDispatch>>.Success([first]));
        var queue = new Mock<IExportJobQueue>(MockBehavior.Strict);
        queue.SetupSequence(x => x.Enqueue(first.RequestId, first.UserId))
            .Throws(new InvalidOperationException("Queue unavailable"))
            .Pass();
        queue.Setup(x => x.Enqueue(second.RequestId, second.UserId));
        var logger = new RecordingLogger<ExportRecoveryService>();
        var services = new ServiceCollection()
            .AddSingleton(repository.Object)
            .AddSingleton(queue.Object)
            .AddSingleton(LocalStorage(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        await using var provider = services.BuildServiceProvider();
        using var recovery = new ExportRecoveryService(provider.GetRequiredService<IServiceScopeFactory>(), logger);

        (await recovery.RecoverAsync(Token)).ShouldSucceed();

        queue.Verify(x => x.Enqueue(first.RequestId, first.UserId), Times.Once);
        queue.Verify(x => x.Enqueue(second.RequestId, second.UserId), Times.Once);
        queue.VerifyNoOtherCalls();
        logger.Entries.Should().ContainSingle();

        // SQL makes the first durable reservation eligible again; the next pass can dispatch it.
        (await recovery.RecoverAsync(Token)).ShouldSucceed();
        repository.Verify(x => x.GetExportDispatchBatchAsync(Token), Times.Exactly(2));
        queue.Verify(x => x.Enqueue(first.RequestId, first.UserId), Times.Exactly(2));
        queue.Verify(x => x.Enqueue(second.RequestId, second.UserId), Times.Once);
        queue.VerifyNoOtherCalls();
        logger.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task ExportJob_LeaseAcquisitionFailure_DoesNotReadDataOrPersistCompletion()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>(MockBehavior.Strict);
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId)));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Failure(DataTableErrors.ExportError()));
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var job = new DataTableExportJob(repository.Object, registry.Object, storage.Object,
            new RecordingLogger<DataTableExportJob>());

        await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Export execution lease could not be acquired.");

        repository.Verify(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()), Times.Once);
        repository.Verify(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
            Times.Once);
        repository.VerifyNoOtherCalls();
        registry.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("{", "[]")]
    [InlineData("{\"filters\":[]}", "[]")]
    [InlineData("[]", "{")]
    public async Task ExportJob_InvalidPersistedPayload_FailsBeforeReadingOrPublishing(string filters, string sorting)
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId) with
            {
                FiltersJson = filters,
                SortingJson = sorting
            }));
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
            DataTableErrors.ExportRequestInvalid().Message, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Success());
        var registry = new Mock<IGridDataProviderRegistry>(MockBehavior.Strict);
        var provider = new Mock<IGridDataProvider>(MockBehavior.Strict);
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var storage = new Mock<IExportFileStorage>(MockBehavior.Strict);
        var job = new DataTableExportJob(repository.Object, registry.Object, storage.Object,
            new RecordingLogger<DataTableExportJob>());

        await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
            .Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Export execution failed.");

        repository.Verify(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), "Failed", null, null,
            DataTableErrors.ExportRequestInvalid().Message, It.IsAny<CancellationToken>()), Times.Once);
        provider.VerifyNoOtherCalls();
        storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("csv")]
    [InlineData("xlsx")]
    public async Task ExportJob_CompletionPersistenceFailure_PreservesPublicationAndRetriesWithNewLease(string format)
    {
        var requestId = Guid.NewGuid();
        var directory = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N"));
        var name = $"WeatherForecasts-{requestId:N}.{format}";
        var path = Path.Combine(directory, name);
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Processing") with { Format = format }));
        var leases = new List<Guid>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .Callback<int, Guid, Guid, CancellationToken>((_, _, lease, _) => leases.Add(lease))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetDefinitionAsync("WeatherForecasts", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataTableDefinitionDto>.Success(Definition()));
        var completions = new List<(Guid Lease, string Status, string? Path, string? Name, string? Error)>();
        repository.Setup(x => x.CompleteExportRequestAsync(requestId, It.IsAny<Guid>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, Guid, string, string?, string?, string?, CancellationToken>((_, lease, status, filePath, fileName, error, _) =>
                completions.Add((lease, status, filePath, fileName, error)))
            .ReturnsAsync(() => completions.Count == 1 ? Result.Failure(DataTableErrors.ExportError()) : Result.Success());
        var provider = new Mock<IGridDataProvider>(MockBehavior.Strict);
        provider.Setup(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PaginatedResponse<Dictionary<string, object>>>.Success(
                PaginatedResponse<Dictionary<string, object>>.Create(
                    [new Dictionary<string, object> { ["Id"] = 1, ["Date"] = DBNull.Value, ["Summary"] = "original" }], 1, 2, 1)));
        var registry = new Mock<IGridDataProviderRegistry>();
        registry.Setup(x => x.Resolve("WeatherForecasts")).Returns(provider.Object);
        var job = new DataTableExportJob(repository.Object, registry.Object, LocalStorage(directory),
            new RecordingLogger<DataTableExportJob>());
        try
        {
            await FluentActions.Awaiting(() => job.ExecuteAsync(requestId, 7, Token))
                .Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Export state persistence failed.");

            Directory.GetFiles(directory).Should().Equal(path);
            if (format == "csv")
                File.ReadAllLines(path).Should().Equal("ID,Fecha,Resumen", "1,,original");
            else
            {
                using var zip = ZipFile.OpenRead(path);
                var sheet = ReadWorkbookXml(zip, "xl/worksheets/sheet1.xml");
                sheet.Descendants(sheet.Root!.Name.Namespace + "t").Last().Value.Should().Be("original");
            }
            var firstPublication = await File.ReadAllBytesAsync(path, Token);
            completions.Should().ContainSingle();

            await job.ExecuteAsync(requestId, 7, Token);

            leases.Should().HaveCount(2).And.OnlyHaveUniqueItems();
            leases.Should().NotContain(Guid.Empty);
            completions.Should().Equal((leases[0], "Completed", path, name, null),
                (leases[1], "Completed", path, name, null));
            provider.Verify(x => x.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), It.IsAny<DataTableDefinitionDto>(),
                It.IsAny<CancellationToken>()), Times.Once);
            Directory.GetFiles(directory).Should().Equal(path);
            (await File.ReadAllBytesAsync(path, Token)).Should().Equal(firstPublication);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportJob_TerminalOrMissingRecord_DoesNothing()
    {
        var requestId = Guid.NewGuid();
        var repository = new Mock<IDataTableRepository>();
        repository.Setup(x => x.ClaimExportRequestAsync(7, requestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Success(true));
        repository.Setup(x => x.GetExportRequestAsync(7, requestId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Success(Record(requestId, status: "Completed")));
        var registry = new Mock<IGridDataProviderRegistry>();
        var job = new DataTableExportJob(
            repository.Object,
            registry.Object,
            new ExportFileStorage(
                Options.Create(new DataTableExportOptions()),
                new RecordingLogger<ExportFileStorage>()),
            new RecordingLogger<DataTableExportJob>());

        await job.ExecuteAsync(requestId, 7, Token);

        repository.Verify(
            x => x.CompleteExportRequestAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        repository.Setup(x => x.GetExportRequestAsync(7, Guid.Empty, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()));
        await job.ExecuteAsync(Guid.Empty, 7, Token);
        repository.Verify(
            x => x.CompleteExportRequestAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task RepositoryExportFailures_ReturnModuleCodes()
    {
        var createRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var create = await createRepository.CreateExportRequestAsync(
            7,
            "WeatherForecasts",
            new ExportRequestPayload("[]", null, "[]", 1, 20, true, null, null),
            Token);
        create.ShouldFail().Code.Should().Be("EXPORT_ERROR");

        var getRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var get = await getRepository.GetExportRequestAsync(7, Guid.NewGuid(), Token);
        get.ShouldFail().Code.Should().Be("EXPORT_ERROR");

        var completeRepository = new DataTableRepository(new ThrowingConnectionFactory(), new RecordingLogger<DataTableRepository>());
        var complete = await completeRepository.CompleteExportRequestAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Completed",
            "file.csv",
            "file.csv",
            null,
            Token);
        complete.ShouldFail().Code.Should().Be("EXPORT_ERROR");
    }

    [Fact]
    public void BackgroundJobExportJobQueue_EnqueuesThroughSharedQueue()
    {
        var jobs = new Mock<IBackgroundJobQueue>();
        var captured = new List<Expression<Func<DataTableExportJob, Task>>>();
        jobs.Setup(x => x.Enqueue<DataTableExportJob>(It.IsAny<Expression<Func<DataTableExportJob, Task>>>()))
            .Callback<Expression<Func<DataTableExportJob, Task>>>(expression => captured.Add(expression))
            .Returns("job-1");
        var queue = new BackgroundJobExportJobQueue(
            jobs.Object,
            new RecordingLogger<BackgroundJobExportJobQueue>());
        var requestId = Guid.NewGuid();

        queue.Enqueue(requestId, 7);

        captured.Should().ContainSingle();
        var call = (MethodCallExpression)((LambdaExpression)captured[0]).Body;
        var args = call.Arguments.Select(argument => Expression.Lambda(argument).Compile().DynamicInvoke()).ToArray();
        args.Should().Equal(requestId, 7, CancellationToken.None);
    }

    [Fact]
    public void BackgroundJobExportJobQueue_WithoutScheduler_LogsWarningAndThrows()
    {
        var jobs = new Mock<IBackgroundJobQueue>();
        jobs.Setup(x => x.Enqueue<DataTableExportJob>(It.IsAny<Expression<Func<DataTableExportJob, Task>>>()))
            .Throws(new InvalidOperationException("Background job processing is not configured."));
        var logger = new RecordingLogger<BackgroundJobExportJobQueue>();
        var queue = new BackgroundJobExportJobQueue(jobs.Object, logger);

        var act = () => queue.Enqueue(Guid.NewGuid(), 7);

        act.Should().Throw<InvalidOperationException>();
        logger.Entries.Should().ContainSingle();
    }
}

