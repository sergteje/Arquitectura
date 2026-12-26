using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

// Decimal strings preserve BIGINT identities across the JSON/JavaScript boundary.
public sealed record OrganizationMembershipDto(string OrganizationId, string Name);
public sealed record OrganizationContextDto(string OrganizationId);
public sealed record ListMyOrganizationsQuery : IQuery<List<OrganizationMembershipDto>>;
public sealed record ResolveOrganizationContextQuery(long? OrganizationId) : IQuery<OrganizationContextDto>;
