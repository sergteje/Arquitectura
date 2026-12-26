using ResulTus;

namespace BuildingBlocks.Abstractions.Documents;

/// <summary>Cross-module contract for opening private documents as the authenticated current actor.</summary>
/// <remarks>Every call rechecks requested organization, ownership, active membership and read
/// permission, ready metadata, expiry and file integrity. The caller owns the verified, seekable
/// stream returned at position zero; SHA-256 is uppercase hex for the same immutable bytes.</remarks>
public interface IAuthorizedDocumentReader
{
    Task<Result<AuthorizedDocumentContent>> OpenAsync(long organizationId, Guid id, CancellationToken token);
}

public sealed record AuthorizedDocumentContent(Stream Content, string FileName, string ContentType, long SizeBytes,
    string Sha256Hex, DateTimeOffset ExpiresAt);
