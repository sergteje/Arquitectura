using BuildingBlocks.Abstractions.Documents;
using ResulTus;

namespace Modules.Documents.Contracts;

public sealed record DocumentDto(Guid Id, string FileName, string ContentType, long SizeBytes, DateTimeOffset ExpiresAt);

/// <summary>Actor is always derived from the authenticated current-user transport, never a request parameter.</summary>
public interface IDocumentService : IAuthorizedDocumentReader
{
    Task<Result<DocumentDto>> UploadAsync(long organizationId, string? fileName, string? contentType, long? declaredLength, Stream input, CancellationToken token);
    Task<Result<DocumentDto>> StatusAsync(long organizationId, Guid id, CancellationToken token);
    Task<Result<bool>> DeleteAsync(long organizationId, Guid id, CancellationToken token);
}
