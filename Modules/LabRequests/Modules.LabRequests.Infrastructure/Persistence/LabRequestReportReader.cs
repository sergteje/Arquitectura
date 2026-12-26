using BuildingBlocks.Abstractions.Requests;
using Modules.LabRequests.Persistence;
using ResulTus;

namespace Modules.LabRequests.Infrastructure.Persistence;

public sealed class LabRequestReportReader(ILabRequestRepository repository) : IAuthorizedLabRequestReportReader
{
    public async Task<Result<LabRequestReportSnapshot>> ReadAsync(int actorUserId, long organizationId, long requestId, CancellationToken token) =>
        (await repository.GetAsync(actorUserId, organizationId, requestId, token)).Match(request =>
            Result<LabRequestReportSnapshot>.Success(new(request.Subject, DateOnly.FromDateTime(request.CreatedAtUtc.UtcDateTime),
                request.Version, request.Lines.OrderBy(line => line.LineNumber).Select(line => line.Text).ToArray())),
            Result<LabRequestReportSnapshot>.Failure);
}
