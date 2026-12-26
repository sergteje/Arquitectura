using BuildingBlocks.Abstractions.Mediator;

namespace Modules.LabRequests.Contracts;

public sealed record SubmitLabRequestBody(string? Version);
public sealed record LabRequestSubmissionDto(string OrganizationId, string RequestId, string State,
    string Version, DateTimeOffset SubmittedAtUtc, string? DocumentNumber = null);
public sealed record SubmitLabRequestCommand(long OrganizationId, long RequestId, string? IdempotencyKey,
    SubmitLabRequestBody Body) : ICommand<LabRequestSubmissionDto>;
