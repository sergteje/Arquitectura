using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BuildingBlocks.Infrastructure.Importing;
using SpreadCheetah;
using SpreadCheetah.Styling;
using ResulTus;
using ResulTus.Testing;
using Xunit;

namespace Arquitectura.Tests.Importing;

public sealed class ImportFileReaderTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Csv_PreservesQuotedRecordsRaggedRowsAndFormulaLikeText()
    {
        using var stream = Csv("\ufeffcode,name\r\n001,\"A, B\"\r\n#literal,\"line 1\nline \"\"2\"\"\"\r\n=1+1,,extra");
        var rows = await Collect(ImportFileReader.ReadCsvAsync(stream, cancellationToken: Token));

        Assert.Equal(4, rows.Count);
        Assert.Equal(new object?[] { "001", "A, B" }, rows[1].Cells);
        Assert.Equal(new object?[] { "#literal", "line 1\nline \"2\"" }, rows[2].Cells);
        Assert.Equal(new object?[] { "=1+1", "", "extra" }, rows[3].Cells);
        Assert.Equal(4L, rows[3].RowNumber);
        Assert.Null(rows[3].Worksheet);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task CsvAcceptsNonSeekableStreamButXlsxRequiresSeekability()
    {
        using var stream = new NonSeekableStream(Encoding.UTF8.GetBytes("a,b\nc,d"));
        var rows = await Collect(ImportFileReader.ReadCsvAsync(stream, cancellationToken: Token));
        Assert.Equal(2, rows.Count);
        Assert.True(stream.CanRead);
        using var workbook = await Workbook();
        using var nonSeekable = new NonSeekableStream(workbook.ToArray());
        await Reject(ImportFileReader.ReadXlsxAsync(nonSeekable, cancellationToken: Token), "IMPORT_INPUT_INVALID");
        Assert.True(nonSeekable.CanRead);
    }

    [Fact]
    public async Task Csv_UsesExplicitDelimiterAndRejectsUnsupportedDelimiter()
    {
        using var stream = Csv("a;\"b;c\"");
        var rows = await Collect(ImportFileReader.ReadCsvAsync(stream, delimiter: ';', cancellationToken: Token));
        Assert.Equal(new object?[] { "a", "b;c" }, Assert.Single(rows).Cells);
        using var invalid = Csv("a:b");
        await Reject(ImportFileReader.ReadCsvAsync(invalid, delimiter: ':', cancellationToken: Token), "IMPORT_INPUT_INVALID");
    }

    [Fact]
    public async Task Csv_RejectsMalformedQuotesAndInvalidUtf8()
    {
        using var malformed = Csv("\"unterminated");
        await Reject(ImportFileReader.ReadCsvAsync(malformed, cancellationToken: Token), "IMPORT_CSV_MALFORMED");
        using var invalid = new MemoryStream([0xff, 0x61]);
        await Reject(ImportFileReader.ReadCsvAsync(invalid, cancellationToken: Token), "IMPORT_CSV_MALFORMED");
    }

    [Fact]
    public async Task Csv_EnforcesByteRowColumnCellAndTextBudgets()
    {
        await RejectCsv("abcd", new() { MaxInputBytes = 3 });
        await RejectCsv("a\nb", new() { MaxRows = 1 });
        await RejectCsv("a,b", new() { MaxColumns = 1 });
        await RejectCsv("a,b\nc,d", new() { MaxCells = 3 });
        await RejectCsv("abcd", new() { MaxCellChars = 3 });
        await RejectCsv("\0discarded", new(), "IMPORT_CSV_MALFORMED");
        await RejectCsv(new string('a', 500), new() { MaxRecordChars = 128 });
        using var exact = Csv("abc");
        Assert.Single(await Collect(ImportFileReader.ReadCsvAsync(exact, new() { MaxInputBytes = 3 }, cancellationToken: Token)));
    }

    [Fact]
    public async Task CancellationAndEarlyDisposalDoNotCloseCallerStream()
    {
        using var stream = Csv("a\nb");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await using (var cursor = ImportFileReader.ReadCsvAsync(stream, cancellationToken: cancellation.Token).GetAsyncEnumerator(Token))
        {
            Assert.True(await cursor.MoveNextAsync());
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await cursor.MoveNextAsync(); });
        }
        Assert.True(stream.CanRead);
        using var early = Csv("a\nb");
        await foreach (var _ in ImportFileReader.ReadCsvAsync(early, cancellationToken: Token))
            break;
        Assert.True(early.CanRead);
    }

    [Fact]
    public async Task Xlsx_ReadsRealWorkbookWithTypesAndMultipleSheets()
    {
        using var workbook = await Workbook();
        var rows = await Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token));

        Assert.Equal(2, rows.Count);
        Assert.Equal("Records", rows[0].Worksheet);
        Assert.Equal(1, rows[0].RowNumber);
        Assert.Equal("001", rows[0].Cells[0]);
        Assert.Equal(42.5d, rows[0].Cells[1]);
        Assert.Equal(true, rows[0].Cells[2]);
        Assert.Equal(new DateTime(2026, 12, 26), rows[0].Cells[3]);
        Assert.Null(rows[0].Cells[4]);
        Assert.Equal("=1+1", rows[0].Cells[5]);
        Assert.Equal(TimeSpan.FromHours(12), rows[0].Cells[6]);
        Assert.Equal("Other", rows[1].Worksheet);
        Assert.Equal("value", rows[1].Cells[0]);
        Assert.True(workbook.CanRead);
    }

    [Fact]
    public async Task Xlsx_RejectsWrongFormatAndArchiveLimits()
    {
        using var invalid = Csv("code,name");
        await Reject(ImportFileReader.ReadXlsxAsync(invalid, cancellationToken: Token), "IMPORT_XLSX_MALFORMED");
        using var workbook = await Workbook();
        await RejectXlsx(workbook, new() { MaxInputBytes = 10 });
        await RejectXlsx(workbook, new() { MaxExpandedBytes = 10 });
        await RejectXlsx(workbook, new() { MaxArchiveEntries = 1 });
        await RejectXlsx(workbook, new() { MaxArchiveEntryBytes = 10 });
        await RejectXlsx(workbook, new() { MaxColumns = 2 });
        await RejectXlsx(workbook, new() { MaxRows = 1 });
        await RejectXlsx(workbook, new() { MaxCellChars = 2 });
    }

    [Fact]
    public async Task Xlsx_CancellationAndEarlyDisposalDoNotCloseCallerStream()
    {
        using var workbook = await Workbook();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await using (var cursor = ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: cancellation.Token).GetAsyncEnumerator(Token))
        {
            Assert.True(await cursor.MoveNextAsync());
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { await cursor.MoveNextAsync(); });
        }
        Assert.True(workbook.CanRead);
        workbook.Position = 0;
        await foreach (var _ in ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token))
            break;
        Assert.True(workbook.CanRead);
    }

    [Theory]
    [InlineData("xl/externalLinks/externalLink1.xml", "<external/>", "IMPORT_XLSX_UNSUPPORTED")]
    [InlineData("xl/worksheets/unreferenced.xml", "<worksheet><f>1+1</f></worksheet>", "IMPORT_XLSX_FORMULA")]
    [InlineData("xl/worksheets/unreferenced.xml", "<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///bad'>]><a>&x;</a>", "IMPORT_XLSX_MALFORMED")]
    [InlineData("xl/_rels/evil.xml.rels", "<Relationships><Relationship TargetMode='External' Target='https://example.invalid'/></Relationships>", "IMPORT_XLSX_UNSUPPORTED")]
    public async Task Xlsx_RejectsActiveContent(string path, string xml, string code)
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(path).Open());
            await writer.WriteAsync(xml.AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), code);
        Assert.True(workbook.CanRead);
    }

    [Fact]
    public async Task Xlsx_RejectsCachedFormulaInActualWorksheetRatherThanReturningItsValue()
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
                xml = await reader.ReadToEndAsync(Token);
            Assert.Contains("<v>42.5</v>", xml, StringComparison.Ordinal);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            await writer.WriteAsync(xml.Replace("<v>42.5</v>", "<f>40+2.5</f><v>42.5</v>", StringComparison.Ordinal).AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_XLSX_FORMULA");
    }

    [Fact]
    public async Task Xlsx_RejectsNativeErrorCell()
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
                xml = await reader.ReadToEndAsync(Token);
            Assert.Contains("<c r=\"B1\"><v>42.5</v></c>", xml, StringComparison.Ordinal);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            await writer.WriteAsync(xml.Replace("<c r=\"B1\"><v>42.5</v></c>", "<c r=\"B1\" t=\"e\"><v>#N/A</v></c>", StringComparison.Ordinal).AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_XLSX_CELL_ERROR");
    }

    [Theory]
    [InlineData("file:///tmp/other.xml")]
    [InlineData("//server/share/file.xml")]
    [InlineData("C:/tmp/file.xml")]
    [InlineData("..\\..\\file.xml")]
    [InlineData("../../file.xml")]
    [InlineData("%2e%2e/file.xml")]
    [InlineData("missing.xml")]
    public async Task Xlsx_RejectsUnsafeRelationshipTarget(string target)
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("xl/_rels/unreferenced.xml.rels").Open());
            await writer.WriteAsync($"<Relationships><Relationship Target='{target}' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet'/></Relationships>".AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), target == "missing.xml" ? "IMPORT_XLSX_MALFORMED" : "IMPORT_XLSX_UNSUPPORTED");
    }

    [Fact]
    public async Task Xlsx_RejectsBinaryWorksheetTargetAndCrcMismatch()
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            using (var part = new StreamWriter(zip.CreateEntry("xl/fake.bin").Open()))
                await part.WriteAsync("<worksheet><f>1+1</f></worksheet>".AsMemory(), Token);
            using var writer = new StreamWriter(zip.CreateEntry("xl/_rels/unreferenced.xml.rels").Open());
            await writer.WriteAsync("<Relationships><Relationship Target='fake.bin' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet'/></Relationships>".AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_XLSX_UNSUPPORTED");

        using var valid = await Workbook();
        var bytes = valid.ToArray();
        // Locate the end-of-central-directory record (writer produces no archive comment)
        // and alter the first central directory entry's CRC while preserving compressed bytes.
        var directoryOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6, 4));
        Assert.Equal(0x02014b50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(directoryOffset, 4)));
        bytes[directoryOffset + 16] ^= 0x80;
        using var corrupted = new MemoryStream(bytes);
        await Reject(ImportFileReader.ReadXlsxAsync(corrupted, cancellationToken: Token), "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task BudgetsCannotBeRaisedAboveHardCeilings()
    {
        using var stream = Csv("a");
        await Reject(ImportFileReader.ReadCsvAsync(stream,
            new() { MaxRows = new ImportReadLimits().MaxRows + 1 }, cancellationToken: Token), "IMPORT_LIMITS_INVALID");
    }

    [Fact]
    public async Task InvalidInputAndLimitsYieldValidationResultWithoutThrowing()
    {
        await Reject(ImportFileReader.ReadCsvAsync(null, cancellationToken: Token), "IMPORT_INPUT_INVALID");
        await Reject(ImportFileReader.ReadXlsxAsync(null, cancellationToken: Token), "IMPORT_INPUT_INVALID");
        using var workbook = await Workbook();
        workbook.Position = 1;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_INPUT_INVALID");
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, new() { MaxRows = 0 }, Token), "IMPORT_LIMITS_INVALID");
    }

    [Fact]
    public async Task Csv_SuccessThenFailureIsTerminalAndUnknownIoFaultPropagates()
    {
        using var csv = Csv("a\nb\nc");
        var results = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadCsvAsync(csv, new() { MaxRows = 1 }, cancellationToken: Token))
            results.Add(row);
        Assert.Equal(2, results.Count);
        Assert.True(results[0].IsSuccess);
        Assert.Equal("IMPORT_LIMIT_EXCEEDED", results.ShouldFailAt(1).Code);
        Assert.True(csv.CanRead);

        using var broken = new FaultingStream();
        await Assert.ThrowsAsync<IOException>(() => Collect(ImportFileReader.ReadCsvAsync(broken, cancellationToken: Token)));
        Assert.True(broken.CanRead);
    }

    [Theory]
    [InlineData("XFE1", "IMPORT_LIMIT_EXCEEDED")]
    [InlineData("A100001", "IMPORT_LIMIT_EXCEEDED")]
    [InlineData("1A", "IMPORT_XLSX_MALFORMED")]
    public async Task Xlsx_RejectsCoordinatesBeforeSylvanCanDropThem(string coordinate, string code)
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
                xml = await reader.ReadToEndAsync(Token);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            await writer.WriteAsync(xml.Replace("</row>", $"<c r=\"{coordinate}\"><v>99</v></c></row>", StringComparison.Ordinal).AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), code);
    }

    [Fact]
    public async Task Xlsx_RejectsMalformedStyleIndexAsResult()
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("xl/worksheets/sheet1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
                xml = await reader.ReadToEndAsync(Token);
            Assert.Contains("<c r=\"B1\">", xml, StringComparison.Ordinal);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open());
            await writer.WriteAsync(xml.Replace("<c r=\"B1\">", "<c r=\"B1\" s=\"999999\">", StringComparison.Ordinal).AsMemory(), Token);
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task Xlsx_PreflightsAlternateWorksheetLocation()
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            foreach (var name in new[] { "xl/worksheets/sheet1.xml", "xl/_rels/workbook.xml.rels", "[Content_Types].xml" })
            {
                var entry = zip.GetEntry(name)!;
                string xml;
                using (var reader = new StreamReader(entry.Open()))
                    xml = await reader.ReadToEndAsync(Token);
                entry.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(name == "xl/worksheets/sheet1.xml" ? "xl/alternate.xml" : name).Open());
                var updated = name == "xl/worksheets/sheet1.xml"
                    ? xml.Replace("</row>", "<c r=\"XFE1\"><v>99</v></c></row>", StringComparison.Ordinal)
                    : xml.Replace("/xl/worksheets/sheet1.xml", "/xl/alternate.xml", StringComparison.Ordinal);
                await writer.WriteAsync(updated.AsMemory(), Token);
            }
        }
        workbook.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_LIMIT_EXCEEDED");
    }

    [Fact]
    public async Task ZeroResourceLimitsAreRejectedBeforeEitherReaderStarts()
    {
        ImportReadLimits[] invalidLimits =
        [
            new() { MaxInputBytes = 0 }, new() { MaxColumns = 0 }, new() { MaxCells = 0 },
            new() { MaxCellChars = 0 }, new() { MaxExpandedBytes = 0 }, new() { MaxArchiveEntries = 0 },
            new() { MaxArchiveEntryBytes = 0 }, new() { MaxMetadataEntryBytes = 0 }
        ];
        using var workbook = await Workbook();
        foreach (var limits in invalidLimits)
        {
            await RejectCsv("a", limits, "IMPORT_LIMITS_INVALID");
            workbook.Position = 0;
            await Reject(ImportFileReader.ReadXlsxAsync(workbook, limits, Token), "IMPORT_LIMITS_INVALID");
            Assert.True(workbook.CanRead);
        }
    }

    [Fact]
    public async Task CsvAcceptsExactCombinedByteRowColumnCellAndTextBudgets()
    {
        using var stream = Csv("a,b");
        var limits = new ImportReadLimits { MaxInputBytes = 3, MaxRows = 1, MaxColumns = 2,
            MaxCells = 2, MaxCellChars = 1, MaxRecordChars = 128 };
        var row = Assert.Single(await Collect(ImportFileReader.ReadCsvAsync(stream, limits, cancellationToken: Token)));
        Assert.Equal(1, row.RowNumber);
        Assert.Equal(new object?[] { "a", "b" }, row.Cells);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task ClosedStreamsAreInvalidInputsForBothReaders()
    {
        using var csv = Csv("a");
        csv.Dispose();
        await Reject(ImportFileReader.ReadCsvAsync(csv, cancellationToken: Token), "IMPORT_INPUT_INVALID");
        using var workbook = await Workbook();
        workbook.Dispose();
        await Reject(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token), "IMPORT_INPUT_INVALID");
    }

    [Fact]
    public async Task PreCancelledImportsPropagateCancellationAndLeaveSourceOpen()
    {
        using var csv = Csv("a");
        using var workbook = await Workbook();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Collect(ImportFileReader.ReadCsvAsync(csv, cancellationToken: cancellation.Token)));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: cancellation.Token)));
        Assert.True(csv.CanRead);
        Assert.True(workbook.CanRead);
    }

    private static async Task Reject(IAsyncEnumerable<Result<ImportedRow>> rows, string code)
    {
        var seenFailure = false;
        await foreach (var result in rows.WithCancellation(Token))
        {
            Assert.False(seenFailure, "A failure must be the terminal result.");
            if (!result.TryGetError(out var error)) continue;
            seenFailure = true;
            Assert.Equal(code, error.Code);
            Assert.Equal(ErrorType.Validation, error.Type);
        }
        Assert.True(seenFailure);
    }

    private sealed class FaultingStream() : MemoryStream([1, 2, 3])
    {
        public override int Read(Span<byte> buffer) => throw new IOException("Unexpected source failure.");
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Unexpected source failure.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException("Unexpected source failure."));
    }

    private sealed class NonSeekableStream(byte[] source) : MemoryStream(source)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    }

    private static MemoryStream Csv(string text) => new(Encoding.UTF8.GetBytes(text));

    private static async Task<List<ImportedRow>> Collect(IAsyncEnumerable<Result<ImportedRow>> rows)
    {
        var result = new List<ImportedRow>();
        await foreach (var row in rows.WithCancellation(Token))
        {
            Assert.True(row.TryGetValue(out var value));
            result.Add(value!);
        }
        return result;
    }

    private static async Task RejectCsv(string text, ImportReadLimits limits, string code = "IMPORT_LIMIT_EXCEEDED")
    {
        using var stream = Csv(text);
        await Reject(ImportFileReader.ReadCsvAsync(stream, limits, cancellationToken: Token), code);
        Assert.True(stream.CanRead);
    }

    private static async Task RejectXlsx(MemoryStream stream, ImportReadLimits limits)
    {
        stream.Position = 0;
        await Reject(ImportFileReader.ReadXlsxAsync(stream, limits, Token), "IMPORT_LIMIT_EXCEEDED");
        Assert.True(stream.CanRead);
    }

    private static async Task<MemoryStream> Workbook()
    {
        var stream = new MemoryStream();
        await using (var spreadsheet = await Spreadsheet.CreateNewAsync(stream,
            new SpreadCheetahOptions { WriteCellReferenceAttributes = true }, Token))
        {
            var date = spreadsheet.AddStyle(new Style { Format = NumberFormat.Custom("yyyy-mm-dd") });
            var time = spreadsheet.AddStyle(new Style { Format = NumberFormat.Custom("hh:mm:ss") });
            await spreadsheet.StartWorksheetAsync("Records", token: Token);
            await spreadsheet.AddRowAsync(new Cell[]
            {
                new("001"), new(42.5d), new(true), new(new DateTime(2026, 12, 26), date), new((string?)null), new("=1+1"), new(0.5d, time),
            }, Token);
            await spreadsheet.StartWorksheetAsync("Other", token: Token);
            await spreadsheet.AddRowAsync(new Cell[] { new("value") }, Token);
            await spreadsheet.FinishAsync(Token);
        }
        stream.Position = 0;
        return stream;
    }
}
