using Modules.LabRequests.Contracts;
using ResulTus;

namespace Modules.LabRequests.Importing;

public sealed record LabRequestImportAvailability(bool Enabled);

/// <summary>Trusted reader output; not a request DTO. SHA represents the verified exact file bytes.</summary>
public sealed record LabRequestImportSnapshot(string Sha256Hex, IReadOnlyList<LabRequestImportRow> Rows)
{
    public bool HasErrors => Rows.Any(row => row.Issues.Any(issue => issue.Severity == "error"));
}

public interface ILabRequestImportReader
{
    Task<Result<LabRequestImportSnapshot>> ReadAsync(long organizationId, Guid documentId, CancellationToken token);
}

public interface ILabRequestImportRepository
{
    Task<Result<bool>> CheckEnabledAsync(int actorUserId, long organizationId, CancellationToken token);

    Task<Result<LabRequestImportPreview>> StorePreviewAsync(int actorUserId, long organizationId, Guid documentId,
        LabRequestImportSnapshot snapshot, CancellationToken token);

    Task<Result<LabRequestImportReceipt>> CommitAsync(int actorUserId, long organizationId, Guid previewId,
        CancellationToken token);
}
