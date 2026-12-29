using System.IO.Compression;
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

    private static async Task RejectBeforeAnyRow(MemoryStream workbook, string code)
    {
        workbook.Position = 0;
        var rows = new List<Result<ImportedRow>>();
        await foreach (var row in ImportFileReader.ReadXlsxAsync(workbook, cancellationToken: Token))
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
