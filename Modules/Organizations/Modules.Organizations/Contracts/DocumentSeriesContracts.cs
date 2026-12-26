using BuildingBlocks.Abstractions.Mediator;

namespace Modules.Organizations.Contracts;

public sealed record DocumentSeriesDto(string FiscalYearId, string? Prefix, int LastIssued, string Version);
public sealed record SetDocumentSeriesRequest(string? Prefix, string? Version);
public sealed record GetDocumentSeriesQuery(long OrganizationId, string FiscalYearId) : IQuery<DocumentSeriesDto>;
public sealed record SetDocumentSeriesCommand(long OrganizationId, string FiscalYearId, SetDocumentSeriesRequest Request)
    : ICommand<DocumentSeriesDto>;
