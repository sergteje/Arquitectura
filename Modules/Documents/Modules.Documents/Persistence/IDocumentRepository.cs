using BuildingBlocks.Abstractions.Documents;
using Modules.Documents.Contracts;
using ResulTus;

namespace Modules.Documents.Persistence;

public sealed record DocumentRecord(Guid Id, string FileName, string ContentType, long SizeBytes, byte[] Sha256, DateTimeOffset ExpiresAt)
{
    public DocumentDto ToDto() => new(Id, FileName, ContentType, SizeBytes, ExpiresAt);
}

public enum DocumentReservation { NotAvailable = 0, Reserved = 1, QuotaExceeded = 2 }

public interface IDocumentRepository
{
    Task<Result<DocumentReservation>> ReserveAsync(long organizationId, int ownerId, Guid id, string fileName, string contentType, CancellationToken token);
    Task<Result<DocumentRecord>> CompleteAsync(long organizationId, int ownerId, Guid id, StoredDocumentFile file, CancellationToken token);
    Task<Result<DocumentRecord>> FindAsync(long organizationId, int ownerId, Guid id, CancellationToken token);
    Task<Result<bool>> MarkDeletedAsync(long organizationId, int ownerId, Guid id, CancellationToken token);
    Task<Result<List<Guid>>> ClaimCleanupAsync(CancellationToken token);
    Task<Result<bool>> ForgetAsync(Guid id, CancellationToken token);
    Task<Result<bool>> ExistsAsync(Guid id, CancellationToken token);
}
