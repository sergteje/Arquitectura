using ResulTus;

namespace Modules.Organizations.Contracts;

// Only feature-owned job UUIDs and current capabilities. Never expose scheduler IDs, args,
// execution leases, raw exception text, filters, source content or storage paths.
public sealed record OrganizationJobItem(Guid Id, string Kind, string State, string Format, DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt, bool CanDownload, bool CanCancel, bool CanRetry, string? ErrorCode);

public sealed record OrganizationJobPage(List<OrganizationJobItem> Items, int Page, int PageSize, long TotalCount);

public interface IOrganizationJobPanel
{
    Task<Result<OrganizationJobPage>> ListAsync(long organizationId, int page, int pageSize, CancellationToken token);
    Task<Result> CancelPdfAsync(long organizationId, Guid id, CancellationToken token);
}
