using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using BuildingBlocks.Abstractions.Documents;
using BuildingBlocks.Abstractions.Errors;
using Microsoft.Extensions.Options;
using ResulTus;

namespace BuildingBlocks.Infrastructure.Documents;

/// <summary>Opaque, immutable local attachments with bounded streaming, atomic publication and integrity checks.</summary>
public sealed class PrivateDocumentFileStore(IOptions<PrivateDocumentStorageOptions> options) : IPrivateDocumentFileStore
{
    private const int BufferSize = 64 * 1024;
    private const int MaxZipEntries = 256;
    private const long MaxZipExpandedBytes = 64L * 1024 * 1024;

    /// <summary>Stable opaque identifier for one configured root; never exposed to HTTP callers.</summary>
    public Result<Guid> ScopeId => RootPath().Match(root =>
    {
        if (OperatingSystem.IsWindows())
            root = root.ToUpperInvariant();
        return Result<Guid>.Success(new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(root)).AsSpan(0, 16)));
    }, Result<Guid>.Failure);

    public Task<Result<StoredDocumentFile>> PublishAsync(Guid id, string contentType, Stream? input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (id == Guid.Empty || input is null || !input.CanRead ||
            contentType is not (DocumentFilePolicy.Pdf or DocumentFilePolicy.Csv or DocumentFilePolicy.Xlsx))
            return Task.FromResult(Result<StoredDocumentFile>.Failure(DocumentFileErrors.Invalid()));

        return EnsureRoot().Match(root => PublishAtRootAsync(root, id, contentType, input, token),
            error => Task.FromResult(Result<StoredDocumentFile>.Failure(error)));
    }

    private static async Task<Result<StoredDocumentFile>> PublishAtRootAsync(string root, Guid id, string contentType, Stream input, CancellationToken token)
    {
        var staged = FilePath(root, id, ".part");
        var published = FilePath(root, id, ".blob");
        var created = false;

        try
        {
            if (File.Exists(published))
                return Result<StoredDocumentFile>.Failure(DocumentFileErrors.Conflict());

            var streamOptions = new FileStreamOptions
            {
                Access = FileAccess.ReadWrite,
                Mode = FileMode.CreateNew,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
                BufferSize = BufferSize
            };
            if (!OperatingSystem.IsWindows())
                streamOptions.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

            long length = 0;
            byte[] digest;
            await using (var file = new FileStream(staged, streamOptions))
            {
                created = true;
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
                try
                {
                    int read;
                    while ((read = await input.ReadAsync(buffer.AsMemory(0, BufferSize), token)) != 0)
                    {
                        length += read;
                        if (length > DocumentFilePolicy.MaxBytes)
                            return Result<StoredDocumentFile>.Failure(DocumentFileErrors.Invalid());
                        hash.AppendData(buffer, 0, read);
                        await file.WriteAsync(buffer.AsMemory(0, read), token);
                    }
                    if (length == 0)
                        return Result<StoredDocumentFile>.Failure(DocumentFileErrors.Invalid());

                    await file.FlushAsync(token);
                    file.Position = 0;
                    var validation = await ValidateContentAsync(file, contentType, token);
                    if (validation.TryGetError(out var invalid))
                        return Result<StoredDocumentFile>.Failure(invalid);

                    digest = hash.GetHashAndReset();
                    file.Flush(flushToDisk: true);
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
                }
            }

            token.ThrowIfCancellationRequested();
            File.Move(staged, published, overwrite: false);
            created = false;
            return Result<StoredDocumentFile>.Success(new(length, digest));
        }
        catch (IOException) when ((!created && File.Exists(staged)) || File.Exists(published))
        {
            return Result<StoredDocumentFile>.Failure(DocumentFileErrors.Conflict());
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            return Result<StoredDocumentFile>.Failure(DocumentFileErrors.StorageFailed());
        }
        finally
        {
            // Only our own staging path may be deleted. A completed .blob is intentionally
            // kept if the following database acknowledgment is ambiguous.
            if (created)
            {
                try { File.Delete(staged); }
                catch (Exception exception) when (IsStorageFailure(exception))
                {
                    // Aged-file recovery retries an unsuccessful cleanup; this path never
                    // returns success for the failed write.
                }
            }
        }
    }

    public Task<Result<Stream>> OpenVerifiedAsync(Guid id, long length, byte[]? sha256, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (id == Guid.Empty || length is <= 0 or > DocumentFilePolicy.MaxBytes || sha256 is not { Length: 32 })
            return Task.FromResult(Result<Stream>.Failure(DocumentFileErrors.NotAvailable()));

        return EnsureRoot().Match(root => OpenAtRootAsync(root, id, length, sha256, token),
            error => Task.FromResult(Result<Stream>.Failure(error)));
    }

    private static async Task<Result<Stream>> OpenAtRootAsync(string root, Guid id, long length, byte[] sha256, CancellationToken token)
    {
        var path = FilePath(root, id, ".blob");
        FileStream? stream = null;
        var transferred = false;
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                return Result<Stream>.Failure(DocumentFileErrors.NotAvailable());

            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
            if (stream.Length != length ||
                !CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(stream, token), sha256))
                return Result<Stream>.Failure(DocumentFileErrors.NotAvailable());
            stream.Position = 0;
            transferred = true;
            return Result<Stream>.Success(stream);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Result<Stream>.Failure(DocumentFileErrors.NotAvailable());
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            return Result<Stream>.Failure(DocumentFileErrors.StorageFailed());
        }
        finally
        {
            if (!transferred && stream is not null)
            {
                try { await stream.DisposeAsync(); }
                catch (Exception exception) when (IsStorageFailure(exception))
                {
                    // There is no successful download to return after a failed open.
                }
            }
        }
    }

    public Result Delete(Guid id)
    {
        if (id == Guid.Empty)
            return Result.Failure(DocumentFileErrors.Invalid());

        return EnsureRoot().Match(root =>
        {
            try
            {
                File.Delete(FilePath(root, id, ".part"));
                File.Delete(FilePath(root, id, ".blob"));
                return Result.Success();
            }
            catch (Exception exception) when (IsStorageFailure(exception))
            {
                return Result.Failure(DocumentFileErrors.StorageFailed());
            }
        }, Result.Failure);
    }

    public Result<List<Guid>> FindAgedFiles(DateTimeOffset olderThan, int limit)
    {
        if (limit is <= 0 or > 1000)
            return Result<List<Guid>>.Failure(DocumentFileErrors.Invalid());

        return EnsureRoot().Match(root =>
        {
            var seen = new HashSet<Guid>();
            try
            {
                foreach (var path in Directory.EnumerateFiles(root))
                {
                    var name = Path.GetFileName(path);
                    if (name.Length != 37 || !(name.EndsWith(".part", StringComparison.Ordinal) || name.EndsWith(".blob", StringComparison.Ordinal)) ||
                        !Guid.TryParseExact(name.AsSpan(0, 32), "N", out var id) || id == Guid.Empty ||
                        !name.AsSpan(0, 32).SequenceEqual(id.ToString("N")) ||
                        File.GetLastWriteTimeUtc(path) >= olderThan.UtcDateTime || !seen.Add(id))
                        continue;
                    if (seen.Count == limit)
                        break;
                }
                return Result<List<Guid>>.Success(seen.ToList());
            }
            catch (Exception exception) when (IsStorageFailure(exception))
            {
                return Result<List<Guid>>.Failure(DocumentFileErrors.StorageFailed());
            }
        }, Result<List<Guid>>.Failure);
    }

    private Result<string> EnsureRoot() => RootPath().Match(root =>
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Directory.CreateDirectory(root);
            else
                Directory.CreateDirectory(root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                return Result<string>.Failure(DocumentFileErrors.StorageFailed());
            if (!OperatingSystem.IsWindows() &&
                (File.GetUnixFileMode(root) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
                return Result<string>.Failure(DocumentFileErrors.StorageFailed());
            return Result<string>.Success(root);
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            return Result<string>.Failure(DocumentFileErrors.StorageFailed());
        }
    }, Result<string>.Failure);

    private Result<string> RootPath()
    {
        try
        {
            return Result<string>.Success(Path.TrimEndingDirectorySeparator(Path.GetFullPath(string.IsNullOrWhiteSpace(options.Value.RootDirectory)
                ? Path.Combine(Path.GetTempPath(), "arquitectura-private-documents")
                : options.Value.RootDirectory)));
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return Result<string>.Failure(DocumentFileErrors.StorageFailed());
        }
    }

    private static string FilePath(string root, Guid id, string suffix) => Path.Combine(root, id.ToString("N") + suffix);

    private static bool IsStorageFailure(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ObjectDisposedException or NotSupportedException;

    private static async Task<Result> ValidateContentAsync(FileStream file, string contentType, CancellationToken token)
    {
        switch (contentType)
        {
            case DocumentFilePolicy.Pdf:
                var header = new byte[5];
                if (file.Length < 10)
                    return Result.Failure(DocumentFileErrors.Invalid());
                await file.ReadExactlyAsync(header, token);
                if (!header.AsSpan().SequenceEqual("%PDF-"u8))
                    return Result.Failure(DocumentFileErrors.Invalid());
                var trailer = new byte[(int)Math.Min(file.Length, 1024)];
                file.Position = file.Length - trailer.Length;
                await file.ReadExactlyAsync(trailer, token);
                return Encoding.ASCII.GetString(trailer).TrimEnd().EndsWith("%%EOF", StringComparison.Ordinal)
                    ? Result.Success() : Result.Failure(DocumentFileErrors.Invalid());

            case DocumentFilePolicy.Csv:
                using (var reader = new StreamReader(file, new UTF8Encoding(false, true), false, BufferSize, leaveOpen: true))
                {
                    var chars = ArrayPool<char>.Shared.Rent(BufferSize);
                    try
                    {
                        int count;
                        while ((count = await reader.ReadAsync(chars.AsMemory(0, BufferSize), token)) != 0)
                            for (var index = 0; index < count; index++)
                                if (char.IsControl(chars[index]) && chars[index] is not ('\t' or '\n' or '\r'))
                                    return Result.Failure(DocumentFileErrors.Invalid());
                    }
                    catch (DecoderFallbackException)
                    {
                        return Result.Failure(DocumentFileErrors.Invalid());
                    }
                    finally { ArrayPool<char>.Shared.Return(chars, clearArray: true); }
                }
                return Result.Success();

            case DocumentFilePolicy.Xlsx:
                return ValidateWorkbook(file, token);

            default:
                return Result.Failure(DocumentFileErrors.Invalid());
        }
    }

    private static Result ValidateWorkbook(Stream file, CancellationToken token)
    {
        // Preflight the classic ZIP end-of-central-directory record before materializing entries.
        // ZIP64/multidisk archives are outside this bounded laboratory profile.
        var tail = new byte[(int)Math.Min(file.Length, 65_557)];
        file.Position = file.Length - tail.Length;
        file.ReadExactly(tail);
        var eocd = tail.AsSpan().LastIndexOf("PK\x05\x06"u8);
        if (eocd < 0 || tail.Length - eocd < 22)
            return Result.Failure(DocumentFileErrors.Invalid());
        var record = tail.AsSpan(eocd);
        var entryCount = BinaryPrimitives.ReadUInt16LittleEndian(record[10..]);
        if (entryCount is 0 or > MaxZipEntries ||
            BinaryPrimitives.ReadUInt16LittleEndian(record[4..]) != 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(record[6..]) != 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(record[8..]) != entryCount ||
            BinaryPrimitives.ReadUInt16LittleEndian(record[20..]) != record.Length - 22)
            return Result.Failure(DocumentFileErrors.Invalid());

        // The declared entry count alone is untrusted. Walk the bounded central
        // directory without allocating entry objects before ZipArchive materializes it.
        var centralSize = BinaryPrimitives.ReadUInt32LittleEndian(record[12..]);
        var centralOffset = BinaryPrimitives.ReadUInt32LittleEndian(record[16..]);
        var centralEnd = (long)centralOffset + centralSize;
        if (centralEnd != file.Length - tail.Length + eocd ||
            !HasBoundedCentralDirectory(file, centralOffset, centralEnd, entryCount, token))
            return Result.Failure(DocumentFileErrors.Invalid());

        file.Position = 0;
        try
        {
            using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            if (archive.Entries.Count != entryCount)
                return Result.Failure(DocumentFileErrors.Invalid());
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long expanded = 0;
            foreach (var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                var name = entry.FullName;
                if (name.Length > 250 || name.StartsWith('/') || name.Contains('\\') || name.Contains(':') ||
                    name.Split('/').Any(part => part is "." or "..") || !names.Add(name) ||
                    name.EndsWith(".bin", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("xl/externalLinks/", StringComparison.OrdinalIgnoreCase) ||
                    entry.Length < 0 || entry.Length > MaxZipExpandedBytes - expanded)
                    return Result.Failure(DocumentFileErrors.Invalid());
                expanded += entry.Length;
            }
            var types = archive.GetEntry("[Content_Types].xml");
            var workbook = archive.GetEntry("xl/workbook.xml");
            if (types is null || workbook is null)
                return Result.Failure(DocumentFileErrors.Invalid());

            var typesResult = ValidateXml(types, isWorkbook: false, token);
            return typesResult.TryGetError(out var error)
                ? Result.Failure(error) : ValidateXml(workbook, isWorkbook: true, token);
        }
        catch (InvalidDataException)
        {
            // Malformed ZIP structures are expected untrusted-input failures.
            return Result.Failure(DocumentFileErrors.Invalid());
        }
    }

    private static bool HasBoundedCentralDirectory(Stream file, long centralOffset, long centralEnd,
        int entryCount, CancellationToken token)
    {
        file.Position = centralOffset;
        Span<byte> header = stackalloc byte[46];
        for (var index = 0; index < entryCount; index++)
        {
            token.ThrowIfCancellationRequested();
            if (centralEnd - file.Position < header.Length)
                return false;
            file.ReadExactly(header);
            if (!header[..4].SequenceEqual("PK\x01\x02"u8))
                return false;
            var nameLength = BinaryPrimitives.ReadUInt16LittleEndian(header[28..]);
            var extraLength = BinaryPrimitives.ReadUInt16LittleEndian(header[30..]);
            var commentLength = BinaryPrimitives.ReadUInt16LittleEndian(header[32..]);
            if (nameLength is 0 or > 250 ||
                BinaryPrimitives.ReadUInt16LittleEndian(header[34..]) != 0 ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[20..]) == uint.MaxValue ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[24..]) == uint.MaxValue ||
                BinaryPrimitives.ReadUInt32LittleEndian(header[42..]) == uint.MaxValue)
                return false;

            var next = file.Position + nameLength + extraLength + commentLength;
            if (next > centralEnd)
                return false;
            file.Position = next;
        }
        return file.Position == centralEnd;
    }

    private static Result ValidateXml(ZipArchiveEntry entry, bool isWorkbook, CancellationToken token)
    {
        const int maxXmlChars = 1_048_576;
        if (entry.Length is <= 0 or > maxXmlChars)
            return Result.Failure(DocumentFileErrors.Invalid());
        try
        {
            using var content = entry.Open();
            using var xml = XmlReader.Create(content, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxXmlChars
            });
            xml.MoveToContent();
            if (isWorkbook)
            {
                if (xml.LocalName != "workbook" || xml.NamespaceURI is not
                    ("http://schemas.openxmlformats.org/spreadsheetml/2006/main" or "http://purl.oclc.org/ooxml/spreadsheetml/main"))
                    return Result.Failure(DocumentFileErrors.Invalid());
            }
            else if (xml.LocalName != "Types" || xml.NamespaceURI != "http://schemas.openxmlformats.org/package/2006/content-types")
                return Result.Failure(DocumentFileErrors.Invalid());

            string? workbookOverride = null;
            string? xmlDefault = null;
            while (xml.Read())
            {
                token.ThrowIfCancellationRequested();
                if (isWorkbook || xml.NodeType != XmlNodeType.Element || xml.Depth != 1 ||
                    xml.NamespaceURI != "http://schemas.openxmlformats.org/package/2006/content-types")
                    continue;
                if (xml.LocalName == "Override" && xml.GetAttribute("PartName") == "/xl/workbook.xml")
                {
                    if (workbookOverride is not null)
                        return Result.Failure(DocumentFileErrors.Invalid());
                    workbookOverride = xml.GetAttribute("ContentType") ?? "";
                }
                else if (xml.LocalName == "Default" &&
                    string.Equals(xml.GetAttribute("Extension"), "xml", StringComparison.OrdinalIgnoreCase))
                {
                    if (xmlDefault is not null)
                        return Result.Failure(DocumentFileErrors.Invalid());
                    xmlDefault = xml.GetAttribute("ContentType") ?? "";
                }
            }

            // OPC permits a part-specific Override OR a Default mapping for its extension.
            // Override takes precedence; SpreadCheetah uses Default for workbook.xml.
            if (!isWorkbook && (workbookOverride ?? xmlDefault) !=
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")
                return Result.Failure(DocumentFileErrors.Invalid());

            return Result.Success();
        }
        catch (XmlException)
        {
            return Result.Failure(DocumentFileErrors.Invalid());
        }
    }
}
