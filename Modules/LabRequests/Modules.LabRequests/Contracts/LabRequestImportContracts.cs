using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

/// <summary>Machine-readable, localizable row feedback. No parser diagnostics are exposed.</summary>
public sealed record LabRequestImportIssue(string Code, string Field, string Severity);

/// <summary>One normalized template row. Only text fields are accepted for laboratory requests.</summary>
public sealed record LabRequestImportRow(long RowNumber, string? Worksheet, string? Subject,
    string? Notes, string? Line, IReadOnlyList<LabRequestImportIssue> Issues);

/// <summary>Immutable preview identity is the opaque private source document id.</summary>
public sealed record LabRequestImportPreview(Guid PreviewId, string Sha256Hex, DateTimeOffset ExpiresAt,
    IReadOnlyList<LabRequestImportRow> Rows, bool CanCommit, int? CommittedCount, DateTimeOffset? CommittedAt);

/// <summary>Persisted receipt returned identically on authorized retries.</summary>
public sealed record LabRequestImportReceipt(Guid PreviewId, int RequestCount, DateTimeOffset CommittedAt);

public sealed record PreviewLabRequestImportCommand(long OrganizationId, Guid DocumentId) : ICommand<LabRequestImportPreview>;
public sealed record CommitLabRequestImportCommand(long OrganizationId, Guid PreviewId) : ICommand<LabRequestImportReceipt>;

