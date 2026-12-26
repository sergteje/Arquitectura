using BuildingBlocks.Abstractions.Errors;
using ResulTus;

namespace BuildingBlocks.Abstractions.Documents;

/// <summary>Private local file storage primitives; callers must authorize metadata access first.</summary>
public interface IPrivateDocumentFileStore
{
    Result<Guid> ScopeId { get; }
    Task<Result<StoredDocumentFile>> PublishAsync(Guid id, string contentType, Stream? input, CancellationToken token);
    Task<Result<Stream>> OpenVerifiedAsync(Guid id, long length, byte[]? sha256, CancellationToken token);
    Result Delete(Guid id);
    Result<List<Guid>> FindAgedFiles(DateTimeOffset olderThan, int limit);
}

public sealed record StoredDocumentFile(long Length, byte[] Sha256);

/// <summary>Laboratory limits and supported attachment types. No inline rendering.</summary>
public static class DocumentFilePolicy
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const int MaxFileNameLength = 120;
    public const string Pdf = "application/pdf";
    public const string Csv = "text/csv";
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static Result<string> ValidateMetadata(string? fileName, string? contentType)
    {
        if (fileName is null || fileName.Length is 0 or > MaxFileNameLength || string.IsNullOrWhiteSpace(fileName) ||
            fileName != fileName.Trim() || fileName.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ||
                c is '/' or '\\' or ':' or '<' or '>' or '"' or '|' or '?' or '*') ||
            fileName is "." or ".." || fileName.StartsWith('.') || fileName.EndsWith('.'))
            return Result<string>.Failure(DocumentFileErrors.Invalid());

        var expected = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => Pdf,
            ".csv" => Csv,
            ".xlsx" => Xlsx,
            _ => null
        };
        if (expected is null || contentType is null || contentType.Length > 150 ||
            !System.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var declared) ||
            !expected.Equals(declared.MediaType, StringComparison.OrdinalIgnoreCase))
            return Result<string>.Failure(DocumentFileErrors.Invalid());

        if (declared.Parameters.Count == 0 || (expected == Csv && declared.Parameters.Count == 1 &&
            string.Equals(declared.CharSet?.Trim('"'), "utf-8", StringComparison.OrdinalIgnoreCase)))
            return Result<string>.Success(expected);

        return Result<string>.Failure(DocumentFileErrors.Invalid());
    }
}
