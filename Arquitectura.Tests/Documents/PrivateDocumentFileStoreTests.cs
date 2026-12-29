using System.IO.Compression;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using BuildingBlocks.Abstractions.Documents;
using ResulTus;
using BuildingBlocks.Infrastructure.Documents;
using Microsoft.Extensions.Options;
using SpreadCheetah;
using Xunit;

namespace Arquitectura.Tests.Documents;

public sealed class PrivateDocumentFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "arquitectura-docs-test-" + Guid.NewGuid().ToString("N"));
    private PrivateDocumentFileStore Store => new(Options.Create(new PrivateDocumentStorageOptions { RootDirectory = _root }));
    private CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("informe.pdf", "application/pdf", "application/pdf")]
    [InlineData("medición.csv", "text/csv; charset=utf-8", "text/csv")]
    [InlineData("medición.csv", "text/csv;charset=UTF-8", "text/csv")]
    [InlineData("medición.csv", "text/csv;charset=iso-8859-1", null)]
    [InlineData("medición.csv", "text/csv; random=value", null)]
    [InlineData("test.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("../informe.pdf", "application/pdf", null)]
    [InlineData(@"..\informe.pdf", "application/pdf", null)]
    [InlineData("C:informe.pdf", "application/pdf", null)]
    [InlineData("informe.pdf", "text/csv", null)]
    [InlineData("informe.html", "text/html", null)]
    [InlineData("informe\r.pdf", "application/pdf", null)]
    public void FileNameAndDeclaredMimeMustAgree(string name, string mime, string? expected)
    {
        var result = DocumentFilePolicy.ValidateMetadata(name, mime);
        if (expected is null)
            AssertFailure(result, "DOCUMENT_INVALID");
        else
            Assert.Equal(expected, Value(result));
    }

    [Fact]
    public void ScopeIsStableAcrossEquivalentRootPathsAndDifferentForOtherRoots()
    {
        var same = new PrivateDocumentFileStore(Options.Create(new PrivateDocumentStorageOptions
            { RootDirectory = _root + Path.DirectorySeparatorChar }));
        var other = new PrivateDocumentFileStore(Options.Create(new PrivateDocumentStorageOptions
            { RootDirectory = _root + "-other" }));
        Assert.Equal(Value(Store.ScopeId), Value(same.ScopeId));
        Assert.NotEqual(Value(Store.ScopeId), Value(other.ScopeId));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Publish_VerifyAndDelete_UsesOpaqueId()
    {
        var id = Guid.NewGuid();
        var data = Encoding.UTF8.GetBytes("Título,Valor\nMedición,1\n");
        using var input = new MemoryStream(data);
        var stored = Value(await Store.PublishAsync(id, DocumentFilePolicy.Csv, input, Token));
        Assert.Equal(data.Length, stored.Length);
        Assert.Equal(SHA256.HashData(data), stored.Sha256);
        Assert.Equal(id.ToString("N") + ".blob", Path.GetFileName(Assert.Single(Directory.GetFiles(_root))));
        await using (var stream = Value(await Store.OpenVerifiedAsync(id, stored.Length, stored.Sha256, Token)))
        {
            using var output = new MemoryStream();
            await stream.CopyToAsync(output, Token);
            Assert.Equal(data, output.ToArray());
        }
        Assert.True(Store.Delete(id).IsSuccess);
        Assert.Empty(Directory.GetFiles(_root));
        Assert.True(Store.Delete(id).IsSuccess); // retry succeeds
    }

    [Fact]
    public async Task Publish_RejectsSpoofedAndInvalidUtf8WithoutPartialFiles()
    {
        foreach (var (mime, bytes) in new[]
        {
            (DocumentFilePolicy.Pdf, "not PDF"u8.ToArray()),
            (DocumentFilePolicy.Csv, new byte[] { 0xC0, 0xAF }),
            (DocumentFilePolicy.Csv, new byte[] { 0, 1, 2 }),
            (DocumentFilePolicy.Xlsx, "not ZIP"u8.ToArray())
        })
        {
            using var input = new MemoryStream(bytes);
            AssertFailure(await Store.PublishAsync(Guid.NewGuid(), mime, input, Token), "DOCUMENT_INVALID");
            Assert.Empty(Directory.GetFiles(_root));
        }
    }

    [Fact]
    public async Task Publish_RequiresActualPdfSignatureAndTrailer()
    {
        var id = Guid.NewGuid();
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        using var input = new MemoryStream();
        Assert.True(PdfReportRenderer.Render(new("Informe", "LAB-10", new DateOnly(2026, 12, 26), [new("Registro", 1)]), input, Token).IsSuccess);
        input.Position = 0;
        var stored = Value(await Store.PublishAsync(id, DocumentFilePolicy.Pdf, input, Token));
        Assert.True(stored.Length > 0);
        await using var opened = Value(await Store.OpenVerifiedAsync(id, stored.Length, stored.Sha256, Token));
        Assert.Equal(0, opened.Position);
    }

    [Fact]
    public async Task Publish_RejectsOversizeStreamAndAlreadyPublishedDestination()
    {
        using (var oversize = new MemoryStream(new byte[DocumentFilePolicy.MaxBytes + 1]))
            AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Csv, oversize, Token), "DOCUMENT_INVALID");
        Assert.Empty(Directory.GetFiles(_root));

        var id = Guid.NewGuid();
        using var original = new MemoryStream("one"u8.ToArray());
        var stored = Value(await Store.PublishAsync(id, DocumentFilePolicy.Csv, original, Token));
        using var replacement = new MemoryStream("two"u8.ToArray());
        AssertFailure(await Store.PublishAsync(id, DocumentFilePolicy.Csv, replacement, Token), "DOCUMENT_STORAGE_CONFLICT");
        await using var opened = Value(await Store.OpenVerifiedAsync(id, stored.Length, stored.Sha256, Token));
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task OpenVerified_FailsOnTamperingAndLengthMismatch()
    {
        var id = Guid.NewGuid();
        using var input = new MemoryStream("abc"u8.ToArray());
        var stored = Value(await Store.PublishAsync(id, DocumentFilePolicy.Csv, input, Token));
        AssertFailure(await Store.OpenVerifiedAsync(id, 4, stored.Sha256, Token), "DOCUMENT_NOT_AVAILABLE");
        await File.WriteAllBytesAsync(Path.Combine(_root, id.ToString("N") + ".blob"), "xyz"u8.ToArray(), Token);
        AssertFailure(await Store.OpenVerifiedAsync(id, stored.Length, stored.Sha256, Token), "DOCUMENT_NOT_AVAILABLE");
    }

    [Fact]
    public async Task Publish_AcceptsActualSpreadCheetahWorkbook()
    {
        using var input = new MemoryStream();
        await using (var workbook = await Spreadsheet.CreateNewAsync(input, new SpreadCheetahOptions(), Token))
        {
            await workbook.StartWorksheetAsync("Datos", token: Token);
            await workbook.AddRowAsync(new Cell[] { new("Registro"), new(1) }, Token);
            await workbook.FinishAsync(Token);
        }
        // Some producers close their output stream; ToArray remains valid for MemoryStream.
        using var copy = new MemoryStream(input.ToArray());
        var stored = Value(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, copy, Token));
        Assert.True(stored.Length > 0);
    }

    [Fact]
    public async Task Publish_ValidatesWorkbookArchiveAndRejectsTraversal()
    {
        using var good = Workbook("[Content_Types].xml", "xl/workbook.xml");
        var stored = Value(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, good, Token));
        Assert.True(stored.Length > 0);
        using var bad = Workbook("[Content_Types].xml", "xl/workbook.xml", "../escape.xml");
        AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, bad, Token), "DOCUMENT_INVALID");
        Assert.Single(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task Publish_RejectsSpoofedZipCentralDirectoryCount()
    {
        using var workbook = Workbook("[Content_Types].xml", "xl/workbook.xml", "xl/extra.xml");
        var bytes = workbook.ToArray();
        // Lower both untrusted count fields but leave the third central entry intact.
        // Validation must count the actual bounded directory before opening ZipArchive.
        var record = bytes.AsSpan(bytes.AsSpan().LastIndexOf("PK\x05\x06"u8));
        BinaryPrimitives.WriteUInt16LittleEndian(record[8..], 2);
        BinaryPrimitives.WriteUInt16LittleEndian(record[10..], 2);
        using var altered = new MemoryStream(bytes);
        AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, altered, Token), "DOCUMENT_INVALID");
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("empty CSV", DocumentFilePolicy.Csv, "")]
    [InlineData("wrong PDF header", DocumentFilePolicy.Pdf, "%BAD-1.0\n%%EOF")]
    [InlineData("missing PDF trailer", DocumentFilePolicy.Pdf, "%PDF-1.0\ntruncated")]
    public async Task Publish_RejectsIncompleteContentWithoutLeavingFiles(string scenario, string mime, string content)
    {
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var result = await Store.PublishAsync(Guid.NewGuid(), mime, input, Token);
        Assert.True(result.TryGetError(out var error), scenario);
        Assert.Equal("DOCUMENT_INVALID", error.Code);
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task Publish_ExistingStagingFileIsAConflictAndIsNotDeleted()
    {
        Assert.True(Store.FindAgedFiles(DateTimeOffset.UnixEpoch, 1).IsSuccess);
        var id = Guid.NewGuid();
        var staged = Path.Combine(_root, id.ToString("N") + ".part");
        await File.WriteAllTextAsync(staged, "existing writer", Token);
        using var input = new MemoryStream("new writer"u8.ToArray());

        AssertFailure(await Store.PublishAsync(id, DocumentFilePolicy.Csv, input, Token), "DOCUMENT_STORAGE_CONFLICT");
        Assert.Equal(staged, Assert.Single(Directory.GetFiles(_root)));
        Assert.Equal("existing writer", await File.ReadAllTextAsync(staged, Token));
    }

    private const string TypesStart = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">";
    private const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string WorkbookOverride = "<Override PartName=\"/xl/workbook.xml\" ContentType=\"" + WorkbookType + "\"/>";
    private const string WorkbookDefault = "<Default Extension=\"xml\" ContentType=\"" + WorkbookType + "\"/>";
    private const string ValidTypes = TypesStart + WorkbookOverride + "</Types>";
    private const string ValidWorkbook = "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"/>";

    [Theory]
    [InlineData("wrong types root", "<Types/>", ValidWorkbook)]
    [InlineData("wrong workbook namespace", ValidTypes, "<workbook/>")]
    [InlineData("empty workbook", ValidTypes, "")]
    [InlineData("duplicate workbook override", TypesStart + WorkbookOverride + WorkbookOverride + "</Types>", ValidWorkbook)]
    [InlineData("duplicate XML default", TypesStart + WorkbookDefault + WorkbookDefault + "</Types>", ValidWorkbook)]
    [InlineData("missing content type mapping", TypesStart + "</Types>", ValidWorkbook)]
    [InlineData("wrong content type mapping", TypesStart + "<Override PartName=\"/xl/workbook.xml\" ContentType=\"text/xml\"/></Types>", ValidWorkbook)]
    [InlineData("malformed workbook XML", ValidTypes, "<workbook")]
    [InlineData("prohibited DTD", ValidTypes, "<!DOCTYPE workbook [<!ENTITY test 'synthetic'>]>" + ValidWorkbook)]
    public async Task Publish_RejectsUnsafeWorkbookMetadataWithoutLeavingFiles(string scenario, string types, string workbook)
    {
        using var input = Archive(("[Content_Types].xml", types), ("xl/workbook.xml", workbook));
        var result = await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, input, Token);
        Assert.True(result.TryGetError(out var error), scenario);
        Assert.Equal("DOCUMENT_INVALID", error.Code);
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task Publish_ValidOverrideTakesPrecedenceOverDifferentXmlDefault()
    {
        using var input = Archive(("[Content_Types].xml", TypesStart +
            "<Default Extension=\"xml\" ContentType=\"text/xml\"/>" + WorkbookOverride + "</Types>"),
            ("xl/workbook.xml", "<workbook xmlns=\"http://purl.oclc.org/ooxml/spreadsheetml/main\"/>"));
        var stored = Value(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, input, Token));
        Assert.True(stored.Length > 0);
        Assert.EndsWith(".blob", Assert.Single(Directory.GetFiles(_root)));
    }

    [Fact]
    public async Task Publish_RejectsMissingWorkbookPart()
    {
        using var input = Archive(("[Content_Types].xml", ValidTypes));
        AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, input, Token), "DOCUMENT_INVALID");
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("xl/externalLinks/link.xml")]
    [InlineData("xl/vbaProject.bin")]
    [InlineData("XL/WORKBOOK.XML")] // duplicates are case-insensitive
    public async Task Publish_RejectsUnsafeWorkbookPartNames(string partName)
    {
        using var input = Archive(("[Content_Types].xml", ValidTypes), ("xl/workbook.xml", ValidWorkbook), (partName, "<extra/>"));
        AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, input, Token), "DOCUMENT_INVALID");
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Theory]
    [InlineData("multidisk")]
    [InlineData("invalid central signature")]
    [InlineData("ZIP64 local header offset")]
    [InlineData("truncated central entry")]
    public async Task Publish_RejectsUnsupportedOrMalformedCentralDirectory(string defect)
    {
        using var workbook = Workbook("[Content_Types].xml", "xl/workbook.xml");
        var bytes = workbook.ToArray();
        var eocd = bytes.AsSpan().LastIndexOf("PK\x05\x06"u8);
        Assert.True(eocd >= 0);
        var centralOffset = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(eocd + 16)));
        switch (defect)
        {
            case "multidisk":
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(eocd + 4), 1);
                break;
            case "invalid central signature":
                bytes[centralOffset] = 0;
                break;
            case "ZIP64 local header offset":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(centralOffset + 42), uint.MaxValue);
                break;
            case "truncated central entry":
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(centralOffset + 30), ushort.MaxValue);
                break;
        }
        using var altered = new MemoryStream(bytes);
        AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Xlsx, altered, Token), "DOCUMENT_INVALID");
        Assert.Empty(Directory.GetFiles(_root));
    }

    [Fact]
    public async Task OpenVerified_RejectsSymlinkEvenWhenTargetMatchesDigest()
    {
        if (OperatingSystem.IsWindows()) // Windows CI may lack symlink creation privilege.
            return;
        var id = Guid.NewGuid();
        var external = Path.Combine(Path.GetTempPath(), "arquitectura-docs-external-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var input = new MemoryStream("abc"u8.ToArray());
            var stored = Value(await Store.PublishAsync(id, DocumentFilePolicy.Csv, input, Token));
            await File.WriteAllTextAsync(external, "abc", Token);
            var path = Path.Combine(_root, id.ToString("N") + ".blob");
            File.Delete(path);
            File.CreateSymbolicLink(path, external);
            AssertFailure(await Store.OpenVerifiedAsync(id, stored.Length, stored.Sha256, Token), "DOCUMENT_NOT_AVAILABLE");
            Assert.True(Store.Delete(id).IsSuccess);
            Assert.Equal("abc", await File.ReadAllTextAsync(external, Token));
        }
        finally { File.Delete(external); }
    }

    [Fact]
    public async Task FindAgedFiles_OnlyReturnsOwnedNamingPatternAndLimit()
    {
        var id = Guid.NewGuid();
        using var input = new MemoryStream("abc"u8.ToArray());
        Assert.True((await Store.PublishAsync(id, DocumentFilePolicy.Csv, input, Token)).IsSuccess);
        File.SetLastWriteTimeUtc(Path.Combine(_root, id.ToString("N") + ".blob"), DateTime.UtcNow.AddHours(-2));
        await File.WriteAllTextAsync(Path.Combine(_root, "unrelated.blob"), "preserve", Token);
        Assert.Equal(id, Assert.Single(Value(Store.FindAgedFiles(DateTimeOffset.UtcNow.AddHours(-1), 1))));
    }

    [Fact]
    public async Task Publish_PreCancelledDoesNotCreateRoot()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        using var input = new MemoryStream("abc"u8.ToArray());
        await Assert.ThrowsAsync<OperationCanceledException>(() => Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Csv, input, source.Token));
        Assert.False(Directory.Exists(_root));
    }

    [Fact]
    public async Task Publish_CancelledWhileReadingDeletesPartial()
    {
        using var source = new CancellationTokenSource();
        using var input = new CancellingInput(source);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Csv, input, source.Token));
        Assert.Empty(Directory.GetFiles(_root));
    }

    private sealed class CancellingInput(CancellationTokenSource source) : MemoryStream("abc"u8.ToArray())
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var count = await base.ReadAsync(buffer, cancellationToken);
            source.Cancel();
            return count;
        }
    }

    [Fact]
    public async Task MisconfiguredOrNonPrivateRootFailsAsResult()
    {
        var invalid = new PrivateDocumentFileStore(Options.Create(new PrivateDocumentStorageOptions { RootDirectory = "\0" }));
        AssertFailure(invalid.ScopeId, "DOCUMENT_STORAGE_FAILED");
        using var content = new MemoryStream("abc"u8.ToArray());
        AssertFailure(await invalid.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Csv, content, Token), "DOCUMENT_STORAGE_FAILED");

        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite |
                UnixFileMode.UserExecute | UnixFileMode.OtherRead);
            File.SetUnixFileMode(_root, UnixFileMode.UserRead | UnixFileMode.UserWrite |
                UnixFileMode.UserExecute | UnixFileMode.OtherRead);
            AssertFailure(await Store.PublishAsync(Guid.NewGuid(), DocumentFilePolicy.Csv, content, Token), "DOCUMENT_STORAGE_FAILED");
            Assert.Empty(Directory.GetFiles(_root));
        }
    }

    [Fact]
    public async Task Store_InvalidMetadataMissingFileAndIoFailureAreTypedResults()
    {
        var id = Guid.NewGuid();
        AssertFailure(await Store.OpenVerifiedAsync(id, 3, new byte[32], Token), "DOCUMENT_NOT_AVAILABLE");
        AssertFailure(await Store.OpenVerifiedAsync(Guid.Empty, 3, new byte[32], Token), "DOCUMENT_NOT_AVAILABLE");
        AssertFailure(await Store.PublishAsync(Guid.Empty, DocumentFilePolicy.Csv, null, Token), "DOCUMENT_INVALID");
        AssertFailure(Store.FindAgedFiles(DateTimeOffset.UtcNow, 0), "DOCUMENT_INVALID");

        using var failing = new FailingInput(new IOException("Disposable private IO failure"));
        AssertFailure(await Store.PublishAsync(id, DocumentFilePolicy.Csv, failing, Token), "DOCUMENT_STORAGE_FAILED");
        Assert.Empty(Directory.GetFiles(_root));

        using var unexpected = new FailingInput(new InvalidOperationException("Unexpected fixture fault"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.PublishAsync(id, DocumentFilePolicy.Csv, unexpected, Token));
        Assert.Empty(Directory.GetFiles(_root));
    }

    private sealed class FailingInput(Exception failure) : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(failure);
    }

    private static T Value<T>(Result<T> result)
    {
        Assert.True(result.TryGetValue(out var value));
        return value!;
    }

    private static void AssertFailure<T>(Result<T> result, string code)
    {
        Assert.True(result.TryGetError(out var error));
        Assert.Equal(code, error.Code);
    }

    private static MemoryStream Workbook(params string[] entries) => Archive(entries.Select(entry =>
        (entry, entry switch
        {
            "[Content_Types].xml" => """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                 <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                </Types>
                """,
            "xl/workbook.xml" => ValidWorkbook,
            _ => "<xml/>"
        })).ToArray());

    private static MemoryStream Archive(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        stream.Position = 0;
        return stream;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
