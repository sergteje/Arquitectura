using BuildingBlocks.Abstractions.Identity;
using ResulTus;
using Xunit;

namespace Arquitectura.Tests.Identity;

public sealed class IdentityAccessContractTests
{
    private sealed record Actor(int? UserId, string? Email, bool IsAuthenticated) : ICurrentUser;

    [Fact]
    public void ActorIdentifierProjectsToSuccessOrUnauthorizedResult()
    {
        ICurrentUser signed = new Actor(42, "fixture@example.invalid", true);
        ICurrentUser anonymous = new Actor(null, null, false);

        Assert.True(signed.UserIdResult.TryGetValue(out var id));
        Assert.Equal(42, id);
        Assert.True(anonymous.UserIdResult.TryGetError(out var error));
        Assert.Equal("AUTH_REQUIRED", error!.Code);
        Assert.Equal(ErrorType.Unauthorized, error.Type);
    }

    [Fact]
    public void PermissionCataloguePreservesAllSixteenPublishedCodes()
    {
        var codes = new[]
        {
            (OrganizationPermissionCodes.ManageRoles, "organizations.roles.manage"),
            (OrganizationPermissionCodes.ManageMembers, "organizations.members.manage"),
            (OrganizationPermissionCodes.ReadRequests, "requests.read"),
            (OrganizationPermissionCodes.ReadOwnRequests, "requests.read.own"),
            (OrganizationPermissionCodes.ReadRequestAudit, "requests.audit.read"),
            (OrganizationPermissionCodes.ReadRequestNotes, "requests.notes.read"),
            (OrganizationPermissionCodes.ManageRequestCustomFields, "requests.customFields.manage"),
            (OrganizationPermissionCodes.WriteRequests, "requests.write"),
            (OrganizationPermissionCodes.ApproveRequests, "requests.approve"),
            (OrganizationPermissionCodes.ExecuteRequests, "requests.execute"),
            (OrganizationPermissionCodes.ReadDocuments, "documents.read"),
            (OrganizationPermissionCodes.WriteDocuments, "documents.write"),
            (OrganizationPermissionCodes.DeleteDocuments, "documents.delete"),
            (OrganizationPermissionCodes.ReadJobs, "jobs.read"),
            (OrganizationPermissionCodes.ManageJobs, "jobs.manage"),
            (OrganizationPermissionCodes.ReadOwnNotifications, "notifications.read.own")
        };

        Assert.Equal(16, codes.Select(pair => pair.Item1).Distinct(StringComparer.Ordinal).Count());
        foreach (var (code, expected) in codes)
        {
            Assert.Equal(expected, code);
            Assert.True(OrganizationPermissionCodes.IsKnown(code));
            Assert.False(OrganizationPermissionCodes.IsKnown(code.ToUpperInvariant()));
            Assert.False(OrganizationPermissionCodes.IsKnown(code + " "));
        }
        Assert.False(OrganizationPermissionCodes.IsKnown(null));
    }
}
