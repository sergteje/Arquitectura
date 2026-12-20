using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Persistence;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableExportStatusQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
public sealed class GetDataTableExportStatusQueryHandler(IDataTableRepository repository)
    : IRequestHandler<GetDataTableExportStatusQuery, DataTableExportStatusDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableExportStatusDto, RequestError>> Handle(
        GetDataTableExportStatusQuery request,
        CancellationToken cancellationToken)
    {
        var result = await repository.GetExportRequestAsync(request.UserId, request.RequestId, cancellationToken);

        return result.Match(
            record => Result<DataTableExportStatusDto>.Success(new DataTableExportStatusDto
            {
                RequestId = record.RequestId,
                Status = record.Status,
                FileName = record.FileName,
                DownloadUrl = null,
                Error = record.ErrorMessage
            }),
            error => Result<DataTableExportStatusDto>.Failure(error)).ToRequestResult();
    }
}
