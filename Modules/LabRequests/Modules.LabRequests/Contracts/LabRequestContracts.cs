using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

// Organization and request identifiers retain full BIGINT precision in browser JSON.
public sealed record SaveLabRequestPrice(string? QuantityMilli, string? UnitPriceMinor);
public sealed record SaveLabRequestPricing(string? Currency, List<SaveLabRequestPrice?>? Lines);
public sealed record LabRequestPriceDto(string QuantityMilli, string UnitPriceMinor, string LineTotalMinor);
public sealed record LabRequestPricingDto(string Currency, string TotalMinor, List<LabRequestPriceDto> Lines);
public sealed record LabRequestLineDto(int LineNumber, string Text);
public sealed record LabRequestSummaryDto(string OrganizationId, string RequestId, string Subject,
    string State, string Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc);
public sealed record LabRequestDto(string OrganizationId, string RequestId, string Subject, string? Notes,
    string State, string Version, DateTimeOffset CreatedAtUtc, DateTimeOffset UpdatedAtUtc,
    List<LabRequestLineDto> Lines)
{
    public LabCustomFieldValuesDto? CustomFields { get; init; }
    public string? DocumentNumber { get; init; }
    public LabRequestPricingDto? Pricing { get; init; }
    // Server-derived conveniences only; every mutation rechecks current SQL authority.
    public bool CanSubmit { get; init; }
    public bool CanApprove { get; init; }
    public bool CanReject { get; init; }
    public bool CanExecute { get; init; }
}
public sealed record LabRequestPage(List<LabRequestSummaryDto> Items, long TotalCount, int Page, int PageSize);
public sealed record SaveLabRequestBody(string? Subject, string? Notes, List<string?>? Lines, string? Version = null,
    SaveLabCustomFieldValues? CustomFields = null, SaveLabRequestPricing? Pricing = null);

public sealed record ListLabRequestsQuery(long OrganizationId, int Page, int PageSize) : IQuery<LabRequestPage>;
public sealed record GetLabRequestQuery(long OrganizationId, long RequestId) : IQuery<LabRequestDto>;
public sealed record CreateLabRequestCommand(long OrganizationId, SaveLabRequestBody Body) : ICommand<LabRequestDto>;
public sealed record UpdateLabRequestCommand(long OrganizationId, long RequestId, SaveLabRequestBody Body) : ICommand<LabRequestDto>;
