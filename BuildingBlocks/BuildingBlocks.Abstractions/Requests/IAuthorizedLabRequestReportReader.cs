using ResulTus;

namespace BuildingBlocks.Abstractions.Requests;

/// <summary>Internal worker-facing projection of request data. Actor comes from a durable trusted job,
/// and the implementation must revalidate current broad requests.read permission and organization scope.</summary>
public interface IAuthorizedLabRequestReportReader
{
    Task<Result<LabRequestReportSnapshot>> ReadAsync(int actorUserId, long organizationId, long requestId, CancellationToken token);
}

/// <summary>Permission-safe neutral report inputs. Deliberately excludes independently protected Notes.</summary>
public sealed record LabRequestReportSnapshot(string Subject, DateOnly CreatedDate, string Version, IReadOnlyList<string> Lines);
