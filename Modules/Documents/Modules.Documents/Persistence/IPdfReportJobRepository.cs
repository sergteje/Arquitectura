using BuildingBlocks.Abstractions.Documents;
using Modules.Documents.Contracts;
using ResulTus;

namespace Modules.Documents.Persistence;

public sealed record PdfReportExecution(long OrganizationId, int OwnerUserId, long RequestId, byte[] SourceVersion,
    string Locale, Guid DocumentId, string? TraceParent = null);

public interface IPdfReportJobRepository
{
    Task<Result<PdfReportJobDto>> CreateAsync(long organizationId, int ownerId, long requestId, Guid id, string locale, CancellationToken token);
    Task<Result<PdfReportJobDto>> FindAsync(long organizationId, int ownerId, Guid id, CancellationToken token);
    Task<Result> CancelAsync(long organizationId, int ownerId, Guid id, CancellationToken token);
    Task<Result<List<Guid>>> ClaimDispatchAsync(CancellationToken token);
    Task<Result<List<PdfReportExecution>>> ClaimAsync(Guid id, Guid executionId, Guid documentId, CancellationToken token);
    Task<Result> CompleteAsync(Guid id, Guid executionId, Guid documentId, StoredDocumentFile file, CancellationToken token);
    Task<Result> ResolveFailureAsync(Guid id, Guid executionId, bool retry, string errorCode, CancellationToken token);
}
