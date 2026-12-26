using ResulTus;

namespace BuildingBlocks.Abstractions.Identity;

/// <summary>Checks an explicit organization and permission against the current signed actor.</summary>
/// <remarks>Never cache a successful result as a grant. A protected write must recheck the
/// actor, organization and effective permission atomically within its SQL transaction.</remarks>
public interface IOrganizationPermissionAccess
{
    Task<Result<long>> RequireAsync(long? organizationId, string permissionCode, CancellationToken cancellationToken);
}

/// <summary>Stable server-side permission codes. Code additions require a corresponding database catalog migration.</summary>
public static class OrganizationPermissionCodes
{
    public const string ManageRoles = "organizations.roles.manage";
    public const string ManageMembers = "organizations.members.manage";
    public const string ReadRequests = "requests.read";
    public const string ReadOwnRequests = "requests.read.own";
    public const string ReadRequestAudit = "requests.audit.read";
    public const string ReadRequestNotes = "requests.notes.read";
    public const string ManageRequestCustomFields = "requests.customFields.manage";
    public const string WriteRequests = "requests.write";
    public const string ApproveRequests = "requests.approve";
    public const string ExecuteRequests = "requests.execute";
    public const string ReadDocuments = "documents.read";
    public const string WriteDocuments = "documents.write";
    public const string DeleteDocuments = "documents.delete";
    public const string ReadJobs = "jobs.read";
    public const string ManageJobs = "jobs.manage";
    public const string ReadOwnNotifications = "notifications.read.own";

    public static bool IsKnown(string? code) => code is ManageRoles or ManageMembers or ReadRequests
        or ReadOwnRequests or ReadRequestAudit or ReadRequestNotes or ManageRequestCustomFields or WriteRequests or ApproveRequests or ExecuteRequests or ReadDocuments or WriteDocuments or DeleteDocuments or ReadJobs or ManageJobs or ReadOwnNotifications;
}
