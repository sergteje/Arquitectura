using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BuildingBlocks.Infrastructure.Importing;
using SpreadCheetah;
using SpreadCheetah.Styling;
using Sylvan.Data.Csv;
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
        await Assert.ThrowsAsync<ArgumentException>(() => Collect(ImportFileReader.ReadXlsxAsync(nonSeekable, cancellationToken: Token)));
        Assert.True(nonSeekable.CanRead);
    }

    [Fact]
    public async Task Csv_UsesExplicitDelimiterAndRejectsUnsupportedDelimiter()
    {
        using var stream = Csv("a;\"b;c\"");
        var rows = await Collect(ImportFileReader.ReadCsvAsync(stream, delimiter: ';', cancellationToken: Token));
        Assert.Equal(new object?[] { "a", "b;c" }, Assert.Single(rows).Cells);
        using var invalid = Csv("a:b");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Collect(ImportFileReader.ReadCsvAsync(invalid, delimiter: ':', cancellationToken: Token)));
    }

    [Fact]
    public async Task Csv_RejectsMalformedQuotesAndInvalidUtf8()
    {
        using var malformed = Csv("\"unterminated");
        await Assert.ThrowsAnyAsync<CsvFormatException>(() => Collect(ImportFileReader.ReadCsvAsync(malformed, cancellationToken: Token)));
        using var invalid = new MemoryStream([0xff, 0x61]);
        await Assert.ThrowsAsync<DecoderFallbackException>(() => Collect(ImportFileReader.ReadCsvAsync(invalid, cancellationToken: Token)));
    }

    [Fact]
    public async Task Csv_EnforcesByteRowColumnCellAndTextBudgets()
    {
        await RejectCsv("abcd", new() { MaxInputBytes = 3 });
        await RejectCsv("a\nb", new() { MaxRows = 1 });
        await RejectCsv("a,b", new() { MaxColumns = 1 });
        await RejectCsv("a,b\nc,d", new() { MaxCells = 3 });
        await RejectCsv("abcd", new() { MaxCellChars = 3 });
        await RejectCsv("\0discarded", new());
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
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(invalid, cancellationToken: Token)));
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
    [InlineData("xl/externalLinks/externalLink1.xml", "<external/>")]
    [InlineData("xl/worksheets/unreferenced.xml", "<worksheet><f>1+1</f></worksheet>")]
    [InlineData("xl/worksheets/unreferenced.xml", "<!DOCTYPE a [<!ENTITY x SYSTEM 'file:///bad'>]><a>&x;</a>")]
    [InlineData("xl/_rels/evil.xml.rels", "<Relationships><Relationship TargetMode='External' Target='https://example.invalid'/></Relationships>")]
    public async Task Xlsx_RejectsActiveContent(string path, string xml)
    {
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(path).Open());
            await writer.WriteAsync(xml.AsMemory(), Token);
        }
        workbook.Position = 0;
        var error = await Record.ExceptionAsync(() => Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token)));
        Assert.True(error is InvalidDataException or System.Xml.XmlException);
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
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token)));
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
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token)));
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
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token)));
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
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token)));

        using var valid = await Workbook();
        var bytes = valid.ToArray();
        // Locate the end-of-central-directory record (writer produces no archive comment)
        // and alter the first central directory entry's CRC while preserving compressed bytes.
        var directoryOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6, 4));
        Assert.Equal(0x02014b50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(directoryOffset, 4)));
        bytes[directoryOffset + 16] ^= 0x80;
        using var corrupted = new MemoryStream(bytes);
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(corrupted, cancellationToken: Token)));
    }

    [Fact]
    public async Task BudgetsCannotBeRaisedAboveHardCeilings()
    {
        using var stream = Csv("a");
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Collect(ImportFileReader.ReadCsvAsync(stream,
            new() { MaxRows = new ImportReadLimits().MaxRows + 1 }, cancellationToken: Token)));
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

    private static async Task<List<ImportedRow>> Collect(IAsyncEnumerable<ImportedRow> rows)
    {
        var result = new List<ImportedRow>();
        await foreach (var row in rows.WithCancellation(Token))
            result.Add(row);
        return result;
    }

    private static async Task RejectCsv(string text, ImportReadLimits limits)
    {
        using var stream = Csv(text);
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadCsvAsync(stream, limits, cancellationToken: Token)));
        Assert.True(stream.CanRead);
    }

    private static async Task RejectXlsx(MemoryStream stream, ImportReadLimits limits)
    {
        stream.Position = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(ImportFileReader.ReadXlsxAsync(stream, limits, Token)));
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
