using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

public sealed record OrganizationSettingsDto(string? BranchId, string Version, bool? ImportEnabled, int? DefaultPageSize,
    bool EffectiveImportEnabled, int EffectiveDefaultPageSize);
public sealed record SetOrganizationSettingsRequest(string? Version, bool? ImportEnabled, int? DefaultPageSize);
public sealed record GetOrganizationSettingsQuery(long OrganizationId, string? BranchId) : IQuery<OrganizationSettingsDto>;
public sealed record SetOrganizationSettingsCommand(long OrganizationId, string? BranchId, SetOrganizationSettingsRequest Request)
    : ICommand<OrganizationSettingsDto>;
