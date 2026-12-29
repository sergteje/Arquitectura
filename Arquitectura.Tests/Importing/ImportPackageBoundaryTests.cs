using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BuildingBlocks.Infrastructure.Importing;
using ResulTus;
using ResulTus.Testing;
using SpreadCheetah;
using Xunit;

namespace Arquitectura.Tests.Importing;

public sealed class ImportPackageBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task XlsxRejectsExcessiveXmlDepthBeforeReaderAndLeavesSourceOpen()
    {
        using var workbook = await Workbook();
        var nested = string.Concat(Enumerable.Repeat("<a>", 130)) +
            string.Concat(Enumerable.Repeat("</a>", 130));
        AddPart(workbook, "xl/unreferenced-depth.xml", nested);
        await RejectBeforeAnyRow(workbook, "IMPORT_LIMIT_EXCEEDED");
    }

    [Theory]
    [InlineData("<Relationship Target='workbook.xml'/>")]
    [InlineData("<Relationship Id='same' Target='workbook.xml'/><Relationship Id='same' Target='workbook.xml'/>")]
    public async Task XlsxRejectsMissingOrDuplicateRelationshipIds(string relationships)
    {
        using var workbook = await Workbook();
        AddPart(workbook, "xl/_rels/unreferenced.xml.rels", "<Relationships>" + relationships + "</Relationships>");
        await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_MALFORMED");
    }

    [Theory]
    [InlineData(".")]
    [InlineData("worksheets//sheet1.xml")]
    public async Task XlsxRejectsAmbiguousRelationshipPathSegments(string target)
    {
        using var workbook = await Workbook();
        AddPart(workbook, "xl/_rels/unreferenced.xml.rels", $"<Relationships><Relationship Id='fixture' Target='{target}'/></Relationships>");
        await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_UNSUPPORTED");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("not-an-int")]
    public async Task XlsxRejectsMalformedWorkbookSheetIdentityBeforeSylvan(string sheetId)
    {
        using var workbook = await Workbook();
        Rewrite(workbook, "xl/workbook.xml", document =>
        {
            var sheet = document.Descendants().First(x => x.Name.LocalName == "sheet");
            sheet.SetAttributeValue("sheetId", sheetId);
        });
        await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task XlsxRejectsDuplicateWorkbookContentType()
    {
        using var workbook = await Workbook();
        Rewrite(workbook, "[Content_Types].xml", document =>
        {
            var root = document.Root!;
            var workbookType = new XElement(root.Name.Namespace + "Override",
                new XAttribute("PartName", "/xl/workbook.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"));
            root.Add(new XElement(workbookType), new XElement(workbookType));
        });
        await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task XlsxRejectsNonWorkbookContentType()
    {
        using var workbook = await Workbook();
        Rewrite(workbook, "[Content_Types].xml", document =>
        {
            var root = document.Root!;
            foreach (var existing in root.Descendants().Where(x => x.Name.LocalName == "Override" && (string?)x.Attribute("PartName") == "/xl/workbook.xml").ToList())
                existing.Remove();
            root.Add(new XElement(root.Name.Namespace + "Override",
                new XAttribute("PartName", "/xl/workbook.xml"),
                new XAttribute("ContentType", "application/octet-stream")));
        });
        await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_UNSUPPORTED");
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("wrong-row")]
    [InlineData("implicit-column")]
    public async Task XlsxRejectsInvalidWorksheetCoordinatesWithoutDroppingCells(string shape)
    {
        using var workbook = await Workbook();
        Rewrite(workbook, "xl/worksheets/sheet1.xml", document =>
        {
            var cells = document.Descendants().Where(x => x.Name.LocalName == "c").ToArray();
            Assert.Equal(2, cells.Length);
            if (shape == "duplicate") cells[1].SetAttributeValue("r", "A1");
            else if (shape == "wrong-row") cells[1].SetAttributeValue("r", "B2");
            else
            {
                cells[0].SetAttributeValue("r", "IV1"); // Column 256, the configured maximum.
                cells[1].SetAttributeValue("r", null);  // Implicit column 257 is invalid.
            }
        });
        await RejectBeforeAnyRow(workbook, shape == "implicit-column" ? "IMPORT_LIMIT_EXCEEDED" : "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task XlsxAggregateCellBudgetIsTerminalAcrossOtherwiseValidWorksheets()
    {
        using var workbook = await Workbook(secondSheet: true);
        var results = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, new ImportReadLimits { MaxCells = 2 }, Token))
            results.Add(row);
        Assert.Equal(2, results.Count);
        Assert.Equal("Records", results[0].ShouldSucceed().Worksheet);
        Assert.Equal("IMPORT_LIMIT_EXCEEDED", results[1].ShouldFail().Code);
        Assert.True(workbook.CanRead);
    }

    [Fact]
    public async Task XlsxAcceptsExactArchiveAndRowBudgetsAndRejectsOneShort()
    {
        using var workbook = await Workbook();
        (string Name, long Length)[] entries;
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Read, leaveOpen: true))
            entries = zip.Entries.Select(e => (e.FullName, e.Length)).ToArray();
        var maxMetadata = entries.Where(entry =>
                !entry.Name.StartsWith("xl/worksheets/", StringComparison.OrdinalIgnoreCase) &&
                !entry.Name.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase))
            .Max(entry => entry.Length);
        var exact = new ImportReadLimits
        {
            MaxInputBytes = workbook.Length,
            MaxArchiveEntries = entries.Length,
            MaxExpandedBytes = entries.Sum(e => e.Length),
            MaxArchiveEntryBytes = entries.Max(e => e.Length),
            MaxMetadataEntryBytes = maxMetadata,
            MaxRows = 1,
            MaxColumns = 2,
            MaxCells = 2,
            MaxCellChars = 5
        };
        await AcceptOneRow(workbook, exact);
        ImportReadLimits[] tooSmall =
        [
            exact with { MaxInputBytes = exact.MaxInputBytes - 1 },
            exact with { MaxArchiveEntries = exact.MaxArchiveEntries - 1 },
            exact with { MaxExpandedBytes = exact.MaxExpandedBytes - 1 },
            exact with { MaxArchiveEntryBytes = exact.MaxArchiveEntryBytes - 1 },
            exact with { MaxMetadataEntryBytes = exact.MaxMetadataEntryBytes - 1 },
            exact with { MaxColumns = 1 }
        ];
        foreach (var limits in tooSmall)
            await RejectBeforeAnyRow(workbook, "IMPORT_LIMIT_EXCEEDED", limits);
    }

    [Fact]
    public async Task XlsxRejectsDangerousAndDuplicateArchivePartNames()
    {
        foreach (var name in new[] { "[Content_Types].xml", "XL/WORKBOOK.XML", "/outside.xml", "xl/../outside.xml",
                     "xl/./outside.xml", "xl/%2e%2e.xml", "xl/name:part.xml", "xl/" + '\\' + "outside.xml", "xl/vbaProject.bin" })
        {
            using var workbook = await Workbook();
            AddPart(workbook, name, "<a/>");
            await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_UNSUPPORTED");
        }
    }

    [Fact]
    public async Task XlsxAcceptsExactXmlDepthAndRejectsOneMore()
    {
        using var workbook = await Workbook();
        AddPart(workbook, "xl/unreferenced-depth.xml",
            string.Concat(Enumerable.Repeat("<a>", 129)) + string.Concat(Enumerable.Repeat("</a>", 129)));
        await AcceptOneRow(workbook);

        using var excessive = await Workbook();
        AddPart(excessive, "xl/unreferenced-depth.xml",
            string.Concat(Enumerable.Repeat("<a>", 130)) + string.Concat(Enumerable.Repeat("</a>", 130)));
        await RejectBeforeAnyRow(excessive, "IMPORT_LIMIT_EXCEEDED");
    }

    [Fact]
    public async Task XlsxRejectsEmptyOrExternalRelationshipWithProperIdentityAndExistingTarget()
    {
        foreach (var relationship in new[]
                 {
                     "<Relationship Id='extra' Target=''/>",
                     "<Relationship Id='extra' Target='workbook.xml' TargetMode='External'/>",
                     "<Relationship Id='extra' Target=' workbook.xml '/>"
                 })
        {
            using var workbook = await Workbook();
            AddPart(workbook, "xl/_rels/unreferenced.xml.rels", "<Relationships>" + relationship + "</Relationships>");
            await RejectBeforeAnyRow(workbook, "IMPORT_XLSX_UNSUPPORTED");
        }
        using var valid = await Workbook();
        AddPart(valid, "xl/_rels/unreferenced.xml.rels", "<Relationships><Relationship Id='extra' Target='workbook.xml'/></Relationships>");
        await AcceptOneRow(valid);
    }

    [Fact]
    public async Task XlsxPreflightsImplicitRowsAndColumnsAtExactLimits()
    {
        const string prefix = "<worksheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'><sheetData>";
        const string suffix = "</sheetData></worksheet>";
        var limits = new ImportReadLimits { MaxRows = 1, MaxColumns = 2 };
        using var valid = await Workbook();
        AddPart(valid, "xl/worksheets/unreferenced.xml", prefix + "<row><c/><c/></row>" + suffix);
        await AcceptOneRow(valid, limits);

        using var tooManyColumns = await Workbook();
        AddPart(tooManyColumns, "xl/worksheets/unreferenced.xml", prefix + "<row><c/><c/><c/></row>" + suffix);
        await RejectBeforeAnyRow(tooManyColumns, "IMPORT_LIMIT_EXCEEDED", limits);

        using var tooManyRows = await Workbook();
        AddPart(tooManyRows, "xl/worksheets/unreferenced.xml", prefix + "<row/><row/>" + suffix);
        await RejectBeforeAnyRow(tooManyRows, "IMPORT_LIMIT_EXCEEDED", limits);

        using var repeated = await Workbook();
        AddPart(repeated, "xl/worksheets/unreferenced.xml", prefix + "<row/><row r='1'/>" + suffix);
        await RejectBeforeAnyRow(repeated, "IMPORT_XLSX_MALFORMED", limits with { MaxRows = 2 });
    }

    [Fact]
    public async Task XlsxAcceptsWorksheetPartLargerThanMetadataBudgetButNotMetadataOfSameSize()
    {
        using var valid = await Workbook();
        string padded = "<a>" + new string('x', 8192) + "</a>";
        AddPart(valid, "xl/worksheets/unreferenced.xml", padded);
        var limits = new ImportReadLimits { MaxArchiveEntryBytes = 16384, MaxMetadataEntryBytes = 4096 };
        await AcceptOneRow(valid, limits);

        using var invalid = await Workbook();
        AddPart(invalid, "xl/unreferenced.xml", padded);
        await RejectBeforeAnyRow(invalid, "IMPORT_LIMIT_EXCEEDED", limits);
    }

    [Fact]
    public async Task XlsxIncludesHiddenRowsAndHiddenWorksheets()
    {
        using var workbook = await Workbook(secondSheet: true);
        Rewrite(workbook, "xl/workbook.xml", document =>
            document.Descendants().Single(element => element.Name.LocalName == "sheet" &&
                (string?)element.Attribute("name") == "Other").SetAttributeValue("state", "hidden"));
        Rewrite(workbook, "xl/worksheets/sheet1.xml", document =>
            document.Descendants().Single(element => element.Name.LocalName == "row").SetAttributeValue("hidden", "1"));
        workbook.Position = 0;
        var rows = new List<ImportedRow>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token))
            rows.Add(row.ShouldSucceed());
        Assert.Equal(2, rows.Count);
        Assert.Equal("Records", rows[0].Worksheet);
        Assert.Equal(new object?[] { "001", "value" }, rows[0].Cells);
        Assert.Equal("Other", rows[1].Worksheet);
        Assert.Equal(new object?[] { "next" }, rows[1].Cells);
        Assert.True(workbook.CanRead);
    }

    [Fact]
    public async Task XlsxRetainsExplicitEmptyTrailingWorksheetRow()
    {
        using var workbook = await Workbook();
        Rewrite(workbook, "xl/worksheets/sheet1.xml", document =>
        {
            var root = document.Root!;
            var dimension = root.Elements().SingleOrDefault(element => element.Name.LocalName == "dimension");
            if (dimension is null)
                root.AddFirst(new XElement(root.Name.Namespace + "dimension", new XAttribute("ref", "A1:B2")));
            else
                dimension.SetAttributeValue("ref", "A1:B2");
            root.Elements().Single(element => element.Name.LocalName == "sheetData")
                .Add(new XElement(root.Name.Namespace + "row", new XAttribute("r", "2")));
        });
        workbook.Position = 0;
        var rows = new List<ImportedRow>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token))
            rows.Add(row.ShouldSucceed());
        Assert.Equal(2, rows.Count);
        Assert.Equal(1, rows[0].RowNumber);
        Assert.Equal(2, rows[1].RowNumber);
        Assert.Equal("Records", rows[1].Worksheet);
        Assert.All(rows[1].Cells, Assert.Null);
        Assert.True(workbook.CanRead);
    }

    [Fact]
    public async Task XlsxValidatesBinaryPartCrcAndPermitsEmptyBinaryPart()
    {
        const string partName = "xl/media/fixture.bin";
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.CreateEntry("xl/media/empty.bin");
            using var binary = zip.CreateEntry(partName).Open();
            binary.Write(new byte[] { 1, 0, 0xff, 2, 3 });
        }
        await AcceptOneRow(workbook);
        var bytes = workbook.ToArray();
        // Locate exactly the binary part in the central directory; all other parts and bytes stay intact.
        var directoryOffset = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(bytes.Length - 6, 4));
        var entryCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(bytes.Length - 12, 2));
        var found = false;
        for (var index = 0; index < entryCount; index++)
        {
            Assert.Equal(0x02014b50u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(directoryOffset, 4)));
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(directoryOffset + 28, 2));
            var extraLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(directoryOffset + 30, 2));
            var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(directoryOffset + 32, 2));
            if (Encoding.UTF8.GetString(bytes.AsSpan(directoryOffset + 46, nameLength)) == partName)
            {
                bytes[directoryOffset + 16] ^= 0x80;
                found = true;
                break;
            }
            directoryOffset += 46 + nameLength + extraLength + commentLength;
        }
        Assert.True(found);
        using var corrupted = new MemoryStream(bytes);
        await RejectBeforeAnyRow(corrupted, "IMPORT_XLSX_MALFORMED");
    }

    [Fact]
    public async Task XlsxAllowsLargeSharedStringsWithinArchiveLimitAndPreservesCellValue()
    {
        const string sharedName = "xl/sharedStrings.xml";
        const string sharedType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/sharedStrings";
        var text = new string('x', 8192);
        using var workbook = await Workbook();
        using (var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true))
            zip.GetEntry(sharedName)?.Delete();
        AddPart(workbook, sharedName,
            "<sst xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' count='2' uniqueCount='2'>" +
            "<si><t>" + text + "</t></si><si><t>value</t></si></sst>");
        Rewrite(workbook, "xl/_rels/workbook.xml.rels", document =>
        {
            var root = document.Root!;
            foreach (var entry in root.Elements().Where(e => (string?)e.Attribute("Type") == sharedType).ToList())
                entry.Remove();
            root.Add(new XElement(root.Name.Namespace + "Relationship", new XAttribute("Id", "fixtureSharedStrings"),
                new XAttribute("Type", sharedType), new XAttribute("Target", "sharedStrings.xml")));
        });
        Rewrite(workbook, "[Content_Types].xml", document =>
        {
            var root = document.Root!;
            foreach (var entry in root.Elements().Where(e => (string?)e.Attribute("PartName") == "/" + sharedName).ToList())
                entry.Remove();
            root.Add(new XElement(root.Name.Namespace + "Override", new XAttribute("PartName", "/" + sharedName),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml")));
        });
        Rewrite(workbook, "xl/worksheets/sheet1.xml", document =>
        {
            var cells = document.Descendants().Where(e => e.Name.LocalName == "c").ToArray();
            Assert.Equal(2, cells.Length);
            for (var index = 0; index < cells.Length; index++)
            {
                cells[index].SetAttributeValue("t", "s");
                cells[index].RemoveNodes();
                cells[index].Add(new XElement(cells[index].Name.Namespace + "v", index));
            }
        });
        workbook.Position = 0;
        var limits = new ImportReadLimits { MaxArchiveEntryBytes = 16384, MaxMetadataEntryBytes = 4096 };
        var rows = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, limits, Token))
            rows.Add(row);
        var actual = Assert.Single(rows).ShouldSucceed();
        Assert.Equal(new object?[] { text, "value" }, actual.Cells);
        Assert.True(workbook.CanRead);
        await RejectBeforeAnyRow(workbook, "IMPORT_LIMIT_EXCEEDED", limits with { MaxArchiveEntryBytes = 4096 });
    }

    [Fact]
    public async Task XlsxResolvesRelativeParentRelationshipsButRejectsEscapeFromArchive()
    {
        using var valid = await Workbook();
        AddPart(valid, "xl/_rels/unreferenced.xml.rels",
            "<Relationships><Relationship Id='fixture' Target='../[Content_Types].xml' Type='urn:fixture'/></Relationships>");
        await AcceptOneRow(valid);

        using var invalid = await Workbook();
        AddPart(invalid, "xl/_rels/unreferenced.xml.rels",
            "<Relationships><Relationship Id='fixture' Target='../../[Content_Types].xml' Type='urn:fixture'/></Relationships>");
        await RejectBeforeAnyRow(invalid, "IMPORT_XLSX_UNSUPPORTED");
    }

    private static async Task AcceptOneRow(MemoryStream workbook, ImportReadLimits? limits = null)
    {
        workbook.Position = 0;
        var rows = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, limits, Token))
            rows.Add(row);
        var actual = Assert.Single(rows).ShouldSucceed();
        Assert.Equal("Records", actual.Worksheet);
        Assert.Equal(1, actual.RowNumber);
        Assert.Equal(new object?[] { "001", "value" }, actual.Cells);
        Assert.True(workbook.CanRead);
    }

    private static async Task RejectBeforeAnyRow(MemoryStream workbook, string code, ImportReadLimits? limits = null)
    {
        workbook.Position = 0;
        var rows = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, limits, Token))
            rows.Add(row);
        var error = Assert.Single(rows).ShouldFail();
        Assert.Equal(code, error.Code);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.True(workbook.CanRead);
    }

    private static void AddPart(MemoryStream workbook, string path, string xml)
    {
        using var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true);
        using var writer = new StreamWriter(zip.CreateEntry(path).Open());
        writer.Write(xml);
    }

    private static void Rewrite(MemoryStream workbook, string path, Action<XDocument> change)
    {
        using var zip = new ZipArchive(workbook, ZipArchiveMode.Update, leaveOpen: true);
        var entry = zip.GetEntry(path)!;
        XDocument document;
        using (var stream = entry.Open()) document = XDocument.Load(stream);
        change(document);
        entry.Delete();
        using var destination = zip.CreateEntry(path).Open();
        document.Save(destination);
    }

    private static async Task<MemoryStream> Workbook(bool secondSheet = false)
    {
        var stream = new MemoryStream();
        await using (var spreadsheet = await Spreadsheet.CreateNewAsync(stream,
            new SpreadCheetahOptions { WriteCellReferenceAttributes = true }, Token))
        {
            await spreadsheet.StartWorksheetAsync("Records", token: Token);
            await spreadsheet.AddRowAsync(new Cell[] { new("001"), new("value") }, Token);
            if (secondSheet)
            {
                await spreadsheet.StartWorksheetAsync("Other", token: Token);
                await spreadsheet.AddRowAsync(new Cell[] { new("next") }, Token);
            }
            await spreadsheet.FinishAsync(Token);
        }
        stream.Position = 0;
        return stream;
    }
}
