using Modules.Organizations.Contracts;
using ResulTus;

namespace Modules.Organizations.Persistence;

public interface IDocumentSeriesRepository
{
    Task<Result<DocumentSeriesDto>> ReadAsync(long organizationId, int actor, long fiscalYearId, CancellationToken token);
    Task<Result<DocumentSeriesDto>> WriteAsync(long organizationId, int actor, long fiscalYearId, string prefix, byte[] version,
        CancellationToken token);
}
