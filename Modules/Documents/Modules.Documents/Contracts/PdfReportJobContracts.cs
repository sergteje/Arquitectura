using ResulTus;

namespace Modules.Documents.Contracts;

public sealed record CreatePdfReportBody(string? Locale = null);

public sealed record PdfReportJobDto(Guid Id, string RequestId, string SourceVersion, string Locale, string State,
    Guid? DocumentId, string? ErrorCode, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

public interface IPdfReportJobService
{
    Task<Result<PdfReportJobDto>> CreateAsync(long organizationId, long requestId, CreatePdfReportBody? body, CancellationToken token);
    Task<Result<PdfReportJobDto>> StatusAsync(long organizationId, Guid id, CancellationToken token);
    Task<Result> CancelAsync(long organizationId, Guid id, CancellationToken token);
}
