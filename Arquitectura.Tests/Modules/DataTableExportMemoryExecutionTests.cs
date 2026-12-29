using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BuildingBlocks.Abstractions.Pagination;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Infrastructure.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using Moq;
using ResulTus;
using Xunit;
using static Arquitectura.Tests.Modules.DataTableExportTests;

namespace Arquitectura.Tests.Modules;

public sealed class DataTableExportMemoryExecutionTests
{
    private const string Reference = "memory://completed-export";
    private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    [Fact]
    public async Task CsvAllFiltered_UsesBoundedPagesAndExactQueryAndSafeValues()
    {
        var record = Record(Guid.NewGuid(), allFiltered: true, page: 2, pageSize: 2) with
        {
            Search = "fixture", SortingJson = """[{"id":"Id","desc":true}]""",
            FiltersJson = """[{"id":"Summary","operator":"contains","value":"fixture"}]"""
        };
        var source = Definition();
        var definition = source with { MaxPageSize = 2, DefaultPageSize = 2, Columns = [.. source.Columns.AsEnumerable().Reverse()] };
        using var fixture = new Fixture(record, definition);
        var date = new DateTimeOffset(2026, 3, 5, 6, 7, 8, TimeSpan.FromHours(1));
        fixture.Pages(Page(1, 2, 3, Row(("id", -2), ("Date", date), ("Summary", "=1+1")),
            Row(("Id", 7), ("Date", DBNull.Value), ("Summary", "a,b\"c"))), Page(2, 2, 3, Row(("Id", 9), ("Summary", "plain"))));

        await fixture.RunAsync(Token);

        fixture.AssertCompleted();
        fixture.Queries.Select(query => (query.Page, query.PageSize)).Should().Equal((1, 2), (2, 2));
        foreach (var query in fixture.Queries)
        {
            query.Search.Should().Be("fixture");
            var sort = Assert.Single(query.Sorting);
            sort.Id.Should().Be("Id");
            sort.Desc.Should().BeTrue();
            var filter = Assert.Single(query.Filters);
            filter.Id.Should().Be("Summary");
            filter.Operator.Should().Be("contains");
            filter.Value!.Value.GetString().Should().Be("fixture");
        }
        var expected = new[] { "ID,Fecha,Resumen", "-2," + date.ToString("O", CultureInfo.InvariantCulture) + ",'=1+1", "7,,\"a,b\"\"c\"", "9,,plain" };
        fixture.Writer.Text.Should().Be(string.Join(Environment.NewLine, expected) + Environment.NewLine);
    }

    [Fact]
    public async Task CsvSinglePage_PreservesRequestedPageWithoutReadingRemainingPages()
    {
        var record = Record(Guid.NewGuid(), page: 3, pageSize: 2);
        using var fixture = new Fixture(record, Definition());
        fixture.Pages(Page(3, 2, 10, Row(("Id", 5), ("Summary", "page-three"))));

        await fixture.RunAsync(Token);

        fixture.AssertCompleted();
        var query = Assert.Single(fixture.Queries);
        (query.Page, query.PageSize).Should().Be((3, 2));
        fixture.Writer.Text.Should().Contain("5,,page-three");
    }

    [Fact]
    public async Task XlsxMemoryWorkbook_PreservesNativeTypesPrecisionDatesAndExplicitText()
    {
        var record = Record(Guid.NewGuid()) with { Format = "xlsx" };
        var template = Definition().Columns[0];
        DataTableColumnDefinitionDto Column(string key, string type, int order) => template with { Key = key, Title = key, DataType = type, Order = order };
        var definition = Definition() with { Columns = [Column("Id", "integer", 1), Column("Number", "decimal", 2),
            Column("Flag", "boolean", 3), Column("Date", "date", 4), Column("Text", "string", 5), Column("Raw", "string", 6)] };
        using var fixture = new Fixture(record, definition);
        fixture.Pages(Page(1, 2, 2,
            Row(("Id", 9_007_199_254_740_993L), ("Number", -123.45m), ("Flag", true), ("Date", new DateOnly(2026, 3, 5)), ("Text", "=1+1"), ("Raw", "_x0041_\u0001")),
            Row(("Id", 123L), ("Number", 123456789012345.67m), ("Flag", false), ("Date", new DateOnly(1899, 12, 31)), ("Text", "  leading  "), ("Raw", DBNull.Value))));

        await fixture.RunAsync(Token);

        fixture.AssertCompleted();
        using var output = new MemoryStream(fixture.Writer.Bytes);
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var xml = XDocument.Load(sheet);
        var cells = xml.Descendants(Sheet + "c").ToDictionary(cell => (string)cell.Attribute("r")!, StringComparer.Ordinal);
        Assert.Empty(xml.Descendants(Sheet + "f"));
        Text("A2", "9007199254740993");
        Number("B2", -123.45m);
        cells["C2"].Attribute("t")!.Value.Should().Be("b");
        cells["C2"].Element(Sheet + "v")!.Value.Should().Be("1");
        Number("D2", (decimal)new DateOnly(2026, 3, 5).ToDateTime(TimeOnly.MinValue).ToOADate());
        cells["D2"].Attribute("s").Should().NotBeNull();
        Text("E2", "=1+1");
        Text("F2", "_x005F_x0041__x0001_");
        Number("A3", 123m);
        Text("B3", "123456789012345.67");
        cells["C3"].Attribute("t")!.Value.Should().Be("b");
        cells["C3"].Element(Sheet + "v")!.Value.Should().Be("0");
        Text("D3", "1899-12-31");
        Text("E3", "  leading  ");

        void Number(string address, decimal expected)
        {
            var cell = cells[address];
            ((string?)cell.Attribute("t") is null or "n").Should().BeTrue();
            decimal.Parse(cell.Element(Sheet + "v")!.Value, NumberStyles.Float, CultureInfo.InvariantCulture).Should().Be(expected);
        }
        void Text(string address, string expected)
        {
            var cell = cells[address];
            cell.Attribute("t")!.Value.Should().Be("inlineStr");
            cell.Descendants(Sheet + "t").Single().Value.Should().Be(expected);
        }
    }

    [Fact]
    public async Task PublishedReference_IsReusedWithoutOpeningStorageOrReadingProvider()
    {
        using var fixture = new Fixture(Record(Guid.NewGuid(), status: "Processing"), Definition()) { Published = Reference };

        await fixture.RunAsync(Token);

        fixture.AssertCompleted(expectWriter: false);
        fixture.Storage.Verify(storage => storage.FindPublished(fixture.FileName), Times.Once);
        fixture.Storage.Verify(storage => storage.OpenWriteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        fixture.Provider.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProviderFailureOrTotalLimit_DoesNotCompleteOrPublish(bool overLimit)
    {
        using var fixture = new Fixture(Record(Guid.NewGuid(), allFiltered: true), Definition());
        if (overLimit)
            fixture.Pages(Page(1, 100, 100_001));
        else
            fixture.ProviderResult = _ => Result<PaginatedResponse<Dictionary<string, object>>>.Failure(DataTableErrors.DataError());

        await FluentActions.Awaiting(() => fixture.RunAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Export execution failed.");

        var state = Assert.Single(fixture.States);
        state.Status.Should().Be("Failed");
        state.Error.Should().Be(overLimit ? DataTableErrors.ExportLimitExceeded().Message : DataTableErrors.ExportDataReadFailed().Message);
        state.Path.Should().BeNull();
        state.Name.Should().BeNull();
        state.Lease.Should().Be(fixture.Lease);
        fixture.Writer.Completions.Should().Be(0);
        fixture.Writer.Disposals.Should().Be(1);
        Assert.Single(fixture.Queries);
    }

    [Fact]
    public async Task CallerCancellationDuringRead_ReleasesExactLeasePendingAndDoesNotPublish()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var fixture = new Fixture(Record(Guid.NewGuid()), Definition());
        fixture.ProviderResult = _ =>
        {
            caller.Cancel();
            throw new OperationCanceledException(caller.Token);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.RunAsync(caller.Token));

        var state = Assert.Single(fixture.States);
        state.Status.Should().Be("Pending");
        state.Lease.Should().Be(fixture.Lease);
        state.Path.Should().BeNull();
        state.Name.Should().BeNull();
        state.Error.Should().BeNull();
        state.Token.IsCancellationRequested.Should().BeFalse();
        fixture.Writer.Completions.Should().Be(0);
        fixture.Writer.Disposals.Should().Be(1);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("deny-before-publication")]
    [InlineData("atomic-completion-denied")]
    public async Task ScopedExport_ReauthorizesDemandAndDiscardsOnlyAfterAtomicDenial(string outcome)
    {
        var record = LabRequestScopedExportTests.Record(Guid.NewGuid());
        using var fixture = new Fixture(record, LabRequestScopedExportTests.Definition)
        {
            DenyBeforePublication = outcome == "deny-before-publication"
        };
        fixture.Pages(Page(1, 100, 1, Row(("Id", "scoped-1"))));
        if (outcome == "atomic-completion-denied")
        {
            fixture.PersistOutcome = _ => Result.Failure(LabRequestGridErrors.Forbidden());
            fixture.Storage.Setup(storage => storage.DiscardScopedPublishedAsync(fixture.FileName, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result.Success());
        }

        await fixture.RunAsync(Token);

        fixture.DefinitionCalls.Should().Be(2);
        fixture.ScopedRepository.Verify(repository => repository.GetDefinitionAsync(101, 12, LabRequestGridAccessMask.OwnRows,
            It.IsAny<CancellationToken>()), Times.Exactly(2));
        fixture.ScopedProvider.Verify(provider => provider.ExecuteAsync(LabRequestScopedExportTests.Scope,
            It.IsAny<DataTableQueryRequestDto>(), LabRequestScopedExportTests.Definition, It.IsAny<CancellationToken>()), Times.Once);
        fixture.Registry.VerifyNoOtherCalls();
        fixture.Provider.VerifyNoOtherCalls();
        var state = Assert.Single(fixture.States);
        if (outcome == "deny-before-publication")
        {
            state.Status.Should().Be("Failed");
            state.Error.Should().Be("Scoped export could not be completed.");
            state.Path.Should().BeNull();
            fixture.Writer.Completions.Should().Be(0);
        }
        else
        {
            state.Status.Should().Be("Completed");
            state.Path.Should().Be(Reference);
            state.Name.Should().Be(fixture.FileName);
            fixture.Writer.Completions.Should().Be(1);
        }
        state.Lease.Should().Be(fixture.Lease);
        fixture.Writer.Disposals.Should().Be(1);
        fixture.Storage.Verify(storage => storage.DiscardScopedPublishedAsync(fixture.FileName, It.IsAny<CancellationToken>()),
            outcome == "atomic-completion-denied" ? Times.Once() : Times.Never());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedTerminalRequest_IsNeverClaimedAndOnlyGlobalAffectsWorkerFailure(bool scoped)
    {
        var record = scoped ? LabRequestScopedExportTests.Record(Guid.NewGuid(), "Failed") : Record(Guid.NewGuid(), status: "Failed");
        using var fixture = new Fixture(record, scoped ? LabRequestScopedExportTests.Definition : Definition());

        if (scoped)
            await fixture.RunAsync(Token);
        else
            await FluentActions.Awaiting(() => fixture.RunAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Export request is already in failed terminal state.");

        fixture.Repository.Verify(repository => repository.ClaimExportRequestAsync(It.IsAny<int>(), record.RequestId,
            It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Empty(fixture.States);
        fixture.Storage.VerifyNoOtherCalls();
        fixture.Provider.VerifyNoOtherCalls();
        fixture.ScopedProvider.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task XlsxValueMatrix_PreservesNumericBoundariesTemporalSemanticsAndUnicode()
    {
        var firstDate = new DateOnly(1900, 3, 1);
        var firstMidnight = firstDate.ToDateTime(TimeOnly.MinValue);
        var localMoment = new DateTime(2026, 3, 5, 12, 0, 0, DateTimeKind.Unspecified);
        var utcMoment = DateTime.SpecifyKind(localMoment, DateTimeKind.Utc);
        var fractionalMoment = localMoment.AddTicks(1);
        (string Key, string Type, object Value, string CellType, string Expected)[] samples =
        [
            ("Byte", "integer", (byte)255, "n", "255"),
            ("SByte", "integer", (sbyte)-128, "n", "-128"),
            ("Short", "integer", (short)-32_768, "n", "-32768"),
            ("UShort", "integer", (ushort)65_535, "n", "65535"),
            ("Int", "integer", int.MinValue, "n", "-2147483648"),
            ("UInt", "integer", uint.MaxValue, "n", "4294967295"),
            ("LongMin", "integer", -999_999_999_999_999L, "n", "-999999999999999"),
            ("LongMax", "integer", 999_999_999_999_999L, "n", "999999999999999"),
            ("ULongMax", "integer", 999_999_999_999_999UL, "n", "999999999999999"),
            ("ULongLarge", "integer", 1_000_000_000_000_000UL, "inlineStr", "1000000000000000"),
            ("Zero", "number", 0d, "n", "0"),
            ("Double", "number", 1.25d, "n", "1.25"),
            ("Tiny", "number", double.Epsilon, "inlineStr", double.Epsilon.ToString(CultureInfo.InvariantCulture)),
            ("NotFinite", "number", double.NaN, "inlineStr", double.NaN.ToString(CultureInfo.InvariantCulture)),
            ("Infinity", "number", double.PositiveInfinity, "inlineStr", double.PositiveInfinity.ToString(CultureInfo.InvariantCulture)),
            ("Float", "number", float.NegativeInfinity, "inlineStr", float.NegativeInfinity.ToString(CultureInfo.InvariantCulture)),
            ("FirstDate", "date", firstDate, "n", firstMidnight.ToOADate().ToString(CultureInfo.InvariantCulture)),
            ("FirstDateTime", "date", firstMidnight, "n", firstMidnight.ToOADate().ToString(CultureInfo.InvariantCulture)),
            ("Moment", "datetime", localMoment, "n", localMoment.ToOADate().ToString(CultureInfo.InvariantCulture)),
            ("UtcMoment", "datetime", utcMoment, "inlineStr", utcMoment.ToString("O", CultureInfo.InvariantCulture)),
            ("FractionalMoment", "datetime", fractionalMoment, "inlineStr", fractionalMoment.ToString("O", CultureInfo.InvariantCulture)),
            ("LiteralMarker", "string", "_x0041_/_x0041", "inlineStr", "_x005F_x0041_/_x0041"),
            ("Emoji", "string", "valid \U0001F600", "inlineStr", "valid \U0001F600"),
            ("HighSurrogate", "string", new string((char)0xD800, 1), "inlineStr", "_xD800_"),
            ("LowSurrogate", "string", "a" + new string((char)0xDC00, 1), "inlineStr", "a_xDC00_"),
            ("Controls", "string", "\tline\n\r\x0e\x1f\uffff", "inlineStr", "\tline\n_x000D__x000E__x001F__xFFFF_")
        ];
        var template = Definition().Columns[0];
        var definition = Definition() with
        {
            Columns = samples.Select((sample, index) => template with { Key = sample.Key, Title = sample.Key, DataType = sample.Type, Order = index + 1 }).ToList()
        };
        using var fixture = new Fixture(Record(Guid.NewGuid()) with { Format = "xlsx" }, definition);
        fixture.Pages(Page(1, 2, 1, Row(samples.Select(sample => (sample.Key, sample.Value)).ToArray())));

        await fixture.RunAsync(Token);

        fixture.AssertCompleted();
        using var output = new MemoryStream(fixture.Writer.Bytes);
        using var zip = new ZipArchive(output, ZipArchiveMode.Read);
        using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var xml = XDocument.Load(sheet);
        var cells = xml.Descendants(Sheet + "c").ToDictionary(cell => (string)cell.Attribute("r")!, StringComparer.Ordinal);
        for (var index = 0; index < samples.Length; index++)
        {
            var sample = samples[index];
            var cell = cells[$"{(char)('A' + index)}2"];
            if (sample.CellType == "n")
            {
                ((string?)cell.Attribute("t") is null or "n").Should().BeTrue(sample.Key);
                decimal.Parse(cell.Element(Sheet + "v")!.Value, NumberStyles.Float, CultureInfo.InvariantCulture)
                    .Should().Be(decimal.Parse(sample.Expected, NumberStyles.Float, CultureInfo.InvariantCulture), sample.Key);
                if (sample.Type == "date") cell.Attribute("s").Should().NotBeNull();
            }
            else
            {
                cell.Attribute("t")!.Value.Should().Be("inlineStr", sample.Key);
                cell.Descendants(Sheet + "t").Single().Value.Should().Be(sample.Expected, sample.Key);
            }
        }
        Assert.Empty(xml.Descendants(Sheet + "f"));
    }

    [Theory]
    [InlineData(32_767, true)]
    [InlineData(32_768, false)]
    public async Task XlsxExactTextLength_EnforcesInclusiveLimitBeforePublication(int length, bool accepted)
    {
        using var fixture = new Fixture(Record(Guid.NewGuid()) with { Format = "xlsx" }, Definition());
        var value = new string('a', length);
        fixture.Pages(Page(1, 2, 1, Row(("Id", 1), ("Summary", value))));

        if (accepted)
        {
            await fixture.RunAsync(Token);
            fixture.AssertCompleted();
            using var output = new MemoryStream(fixture.Writer.Bytes);
            using var zip = new ZipArchive(output, ZipArchiveMode.Read);
            using var sheet = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            var xml = XDocument.Load(sheet);
            var cell = xml.Descendants(Sheet + "c").Single(cell => (string?)cell.Attribute("r") == "C2");
            cell.Descendants(Sheet + "t").Single().Value.Should().Be(value);
        }
        else
        {
            await FluentActions.Awaiting(() => fixture.RunAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("Export execution failed.");
            var state = Assert.Single(fixture.States);
            state.Status.Should().Be("Failed");
            state.Error.Should().Be(DataTableErrors.ExportLimitExceeded().Message);
            state.Path.Should().BeNull();
            fixture.Writer.Completions.Should().Be(0);
            fixture.Writer.Disposals.Should().Be(1);
        }
    }

    [Fact]
    public async Task CsvValues_AlwaysEscapeLeadingDelimiterAndNeutralizeSpreadsheetFormulaMarkers()
    {
        using var fixture = new Fixture(Record(Guid.NewGuid(), pageSize: 5), Definition());
        fixture.Pages(Page(1, 5, 5, Row(("Id", -1), ("Summary", ",first")), Row(("Id", (sbyte)-2), ("Summary", "\ttext")),
            Row(("Id", (short)-3), ("Summary", "  ＠calc")), Row(("Id", 4), ("Summary", "\nline")), Row(("Id", 5), ("Summary", "-formula"))));

        await fixture.RunAsync(Token);

        fixture.AssertCompleted();
        var expected = new[] { "ID,Fecha,Resumen", "-1,,\",first\"", "-2,,'\ttext", "-3,,'  ＠calc", "4,,\"'\nline\"", "5,,'-formula" };
        fixture.Writer.Text.Should().Be(string.Join(Environment.NewLine, expected) + Environment.NewLine);
    }

    [Fact]
    public async Task PreCancelledWorker_DoesNotObserveLookupOrClaimOrStorage()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
        caller.Cancel();
        using var fixture = new Fixture(Record(Guid.NewGuid()), Definition());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.RunAsync(caller.Token));

        fixture.Repository.VerifyNoOtherCalls();
        fixture.Storage.VerifyNoOtherCalls();
        fixture.Provider.VerifyNoOtherCalls();
        Assert.Empty(fixture.States);
    }

    [Fact]
    public async Task WriterCompletionFailure_RecordsFailedStateWithoutPublishingReference()
    {
        using var fixture = new Fixture(Record(Guid.NewGuid()), Definition());
        fixture.Pages(Page(1, 2, 1, Row(("Id", 1))));
        fixture.Writer.CompletionOutcome = Result<string>.Failure(DataTableErrors.ExportFailed());

        await FluentActions.Awaiting(() => fixture.RunAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Export execution failed.");

        var state = Assert.Single(fixture.States);
        state.Status.Should().Be("Failed");
        state.Error.Should().Be(DataTableErrors.ExportFailed().Message);
        state.Path.Should().BeNull();
        state.Name.Should().BeNull();
        state.Lease.Should().Be(fixture.Lease);
        fixture.Writer.Completions.Should().Be(1);
        fixture.Writer.Disposals.Should().Be(1);
    }

    [Fact]
    public async Task AmbiguousCompletionPersistenceFailure_NeverOverwritesOrDiscardsPublishedReference()
    {
        using var fixture = new Fixture(Record(Guid.NewGuid()), Definition());
        fixture.Pages(Page(1, 2, 1, Row(("Id", 1))));
        fixture.PersistOutcome = _ => Result.Failure(DataTableErrors.ExportError());

        await FluentActions.Awaiting(() => fixture.RunAsync(Token)).Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("Export state persistence failed.");

        fixture.AssertCompleted();
        fixture.Storage.Verify(storage => storage.DiscardScopedPublishedAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ScopedInitialDefinitionDenied_FailsWithoutOpeningOrReadingAnything()
    {
        using var fixture = new Fixture(LabRequestScopedExportTests.Record(Guid.NewGuid()), LabRequestScopedExportTests.Definition)
        {
            DenyInitialDefinition = true
        };

        await fixture.RunAsync(Token);

        fixture.DefinitionCalls.Should().Be(1);
        var state = Assert.Single(fixture.States);
        state.Status.Should().Be("Failed");
        state.Error.Should().Be("Scoped export could not be completed.");
        state.Path.Should().BeNull();
        fixture.Storage.VerifyNoOtherCalls();
        fixture.Provider.VerifyNoOtherCalls();
        fixture.ScopedProvider.VerifyNoOtherCalls();
    }

    private static Dictionary<string, object> Row(params (string Key, object Value)[] values) =>
        values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

    private static PaginatedResponse<Dictionary<string, object>> Page(int page, int size, int total, params Dictionary<string, object>[] items) =>
        PaginatedResponse<Dictionary<string, object>>.Create(items.ToList(), page, size, total);

    private sealed record State(Guid Lease, string Status, string? Path, string? Name, string? Error, CancellationToken Token);

    private sealed class MemoryWriter : IExportFileWriter, IDisposable
    {
        private readonly MemoryStream _content = new();
        public Stream Content => _content;
        public byte[] Bytes => _content.ToArray();
        public string Text => Encoding.UTF8.GetString(Bytes);
        public int Completions { get; private set; }
        public int Disposals { get; private set; }
        public Result<string> CompletionOutcome { get; set; } = Result<string>.Success(Reference);
        public Task<Result<string>> CompleteAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Completions++;
            return Task.FromResult(CompletionOutcome);
        }
        public ValueTask DisposeAsync()
        {
            Disposals++;
            _content.Dispose();
            return ValueTask.CompletedTask;
        }
        public void Dispose() => _content.Dispose();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ExportRequestRecord _record;
        private readonly DataTableDefinitionDto _definition;
        private readonly int _userId;
        public Mock<IDataTableRepository> Repository { get; } = new(MockBehavior.Strict);
        public Mock<IGridDataProviderRegistry> Registry { get; } = new(MockBehavior.Strict);
        public Mock<IGridDataProvider> Provider { get; } = new(MockBehavior.Strict);
        public Mock<IExportFileStorage> Storage { get; } = new(MockBehavior.Strict);
        public Mock<ILabRequestGridRepository> ScopedRepository { get; } = new(MockBehavior.Strict);
        public Mock<ILabRequestGridProvider> ScopedProvider { get; } = new(MockBehavior.Strict);
        public MemoryWriter Writer { get; } = new();
        public List<State> States { get; } = [];
        public List<DataTableQueryRequestDto> Queries { get; } = [];
        public Guid Lease { get; private set; }
        public string FileName { get; }
        public string? Published { get; init; }
        public bool DenyBeforePublication { get; init; }
        public bool DenyInitialDefinition { get; init; }
        public int DefinitionCalls { get; private set; }
        public Func<string, Result> PersistOutcome { get; set; } = _ => Result.Success();
        public Func<DataTableQueryRequestDto, Result<PaginatedResponse<Dictionary<string, object>>>> ProviderResult { get; set; } =
            _ => Result<PaginatedResponse<Dictionary<string, object>>>.Failure(DataTableErrors.DataError());

        public Fixture(ExportRequestRecord record, DataTableDefinitionDto definition)
        {
            _record = record;
            _definition = definition;
            _userId = record.ActorUserId ?? 7;
            FileName = $"{record.TableKey}-{record.RequestId:N}.{record.Format}";
            var scoped = record.OrganizationId is not null;
            Repository.Setup(repository => repository.GetExportRequestAsync(_userId, record.RequestId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(scoped ? Result<ExportRequestRecord>.Failure(DataTableErrors.ExportNotFound()) : Result<ExportRequestRecord>.Success(record));
            Repository.Setup(repository => repository.ClaimExportRequestAsync(_userId, record.RequestId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Callback<int, Guid, Guid, CancellationToken>((_, _, lease, _) => Lease = lease).ReturnsAsync(Result<bool>.Success(true));
            Repository.Setup(repository => repository.CompleteExportRequestAsync(record.RequestId, It.IsAny<Guid>(), It.IsAny<string>(),
                    It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns((Guid _, Guid lease, string status, string? path, string? name, string? error, CancellationToken token) =>
                {
                    States.Add(new State(lease, status, path, name, error, token));
                    return Task.FromResult(PersistOutcome(status));
                });
            Storage.Setup(storage => storage.FindPublished(FileName)).Returns(() => Published);
            Storage.Setup(storage => storage.OpenWriteAsync(FileName, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IExportFileWriter>.Success(Writer));
            if (scoped)
            {
                ScopedRepository.Setup(repository => repository.ResolveWorkerExportAsync(_userId, record.RequestId, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<ExportRequestRecord>.Success(record));
                ScopedRepository.Setup(repository => repository.GetDefinitionAsync(101, 12, LabRequestGridAccessMask.OwnRows, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => (++DefinitionCalls == 1 && DenyInitialDefinition) || (DefinitionCalls > 1 && DenyBeforePublication)
                        ? Result<LabRequestGridDefinition>.Failure(LabRequestGridErrors.Forbidden())
                        : Result<LabRequestGridDefinition>.Success(new(LabRequestScopedExportTests.Scope, _definition)));
                ScopedProvider.Setup(provider => provider.ExecuteAsync(LabRequestScopedExportTests.Scope, It.IsAny<DataTableQueryRequestDto>(), _definition, It.IsAny<CancellationToken>()))
                    .Returns((LabRequestGridAccess _, DataTableQueryRequestDto query, DataTableDefinitionDto _, CancellationToken _) => Read(query));
            }
            else
            {
                Repository.Setup(repository => repository.GetDefinitionAsync(record.TableKey, It.IsAny<CancellationToken>()))
                    .ReturnsAsync(Result<DataTableDefinitionDto>.Success(definition));
                Registry.Setup(registry => registry.Resolve(record.TableKey)).Returns(Provider.Object);
                Provider.Setup(provider => provider.ExecuteAsync(It.IsAny<DataTableQueryRequestDto>(), _definition, It.IsAny<CancellationToken>()))
                    .Returns((DataTableQueryRequestDto query, DataTableDefinitionDto _, CancellationToken _) => Read(query));
            }
        }

        private Task<Result<PaginatedResponse<Dictionary<string, object>>>> Read(DataTableQueryRequestDto query)
        {
            Queries.Add(query);
            return Task.FromResult(ProviderResult(query));
        }

        public void Pages(params PaginatedResponse<Dictionary<string, object>>[] pages)
        {
            var remaining = new Queue<PaginatedResponse<Dictionary<string, object>>>(pages);
            ProviderResult = _ => remaining.TryDequeue(out var page)
                ? Result<PaginatedResponse<Dictionary<string, object>>>.Success(page)
                : Result<PaginatedResponse<Dictionary<string, object>>>.Failure(DataTableErrors.DataError());
        }

        public Task RunAsync(CancellationToken token) => new DataTableExportJob(Repository.Object, Registry.Object, Storage.Object,
            NullLogger<DataTableExportJob>.Instance, ScopedRepository.Object, ScopedProvider.Object).ExecuteAsync(_record.RequestId, _userId, token);

        public void AssertCompleted(bool expectWriter = true)
        {
            var state = Assert.Single(States);
            state.Status.Should().Be("Completed");
            state.Lease.Should().Be(Lease).And.NotBeEmpty();
            state.Path.Should().Be(Reference);
            state.Name.Should().Be(FileName);
            state.Error.Should().BeNull();
            Writer.Completions.Should().Be(expectWriter ? 1 : 0);
            Writer.Disposals.Should().Be(expectWriter ? 1 : 0);
        }

        public void Dispose() => Writer.Dispose();
    }
}
