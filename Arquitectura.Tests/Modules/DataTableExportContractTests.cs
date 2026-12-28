using System.Text.Json;
using Arquitectura.Tests.Persistence;
using BuildingBlocks.AspNetCore;
using FluentAssertions;
using Moq;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Handlers;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Testing;
using Xunit;
using static Arquitectura.Tests.Modules.DataTableExportTests;

namespace Arquitectura.Tests.Modules;

/// <summary>In-process export contract tests separated from file/job I/O for the fixed mutation shard.</summary>
public sealed class DataTableExportContractTests
{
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
    public void ExportStatusValidator_RequiresRequestId()
    {
        var validator = new GetDataTableExportStatusQueryValidator();

        validator.TestValidate(new GetDataTableExportStatusQuery(Guid.Empty, 1))
            .ShouldHaveValidationErrorFor(x => x.RequestId);
        validator.TestValidate(new GetDataTableExportStatusQuery(Guid.NewGuid(), 1))
            .IsValid.Should().BeTrue();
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
}
