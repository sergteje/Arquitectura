using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableExportStatusQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
public sealed class GetDataTableExportStatusQueryHandler(IDataTableRepository repository)
    : IRequestHandler<GetDataTableExportStatusQuery, DataTableExportStatusDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableExportStatusDto, RequestError>> Handle(
        GetDataTableExportStatusQuery request,
        CancellationToken cancellationToken)
    {
        var result = await repository.GetExportRequestAsync(request.UserId, request.RequestId, cancellationToken);

        return result.Ensure(record => GridAccessPolicy.IsSharedTable(record.TableKey),
            DataTableErrors.ExportNotFound()).Map(record =>
        {
            var ready = record.Status == "Completed"
                && !string.IsNullOrWhiteSpace(record.FilePath)
                && (record.ExpiresAt is null || record.ExpiresAt >= DateTime.UtcNow);

            return new DataTableExportStatusDto
            {
                RequestId = record.RequestId,
                Status = record.Status,
                FileName = record.FileName,
                DownloadUrl = ready
                    ? $"/api/datatable/exports/{record.RequestId}/download"
                    : null,
                Error = record.ErrorMessage
            };
        }).ToRequestResult();
    }
}

/// <summary>Handles <see cref="GetDataTableExportDownloadQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="fileStorage">The export file storage.</param>
public sealed class GetDataTableExportDownloadQueryHandler(
    IDataTableRepository repository,
    IExportFileStorage fileStorage)
    : IRequestHandler<GetDataTableExportDownloadQuery, DataTableExportDownload>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableExportDownload, RequestError>> Handle(
        GetDataTableExportDownloadQuery request,
        CancellationToken cancellationToken)
    {
        var result = await repository.GetExportRequestAsync(
                request.UserId,
                request.RequestId,
                cancellationToken)
            .EnsureAsync(
                (record, _) => ValueTask.FromResult(GridAccessPolicy.IsSharedTable(record.TableKey)),
                DataTableErrors.ExportNotFound(),
                cancellationToken)
            .EnsureAsync(
                (record, _) => ValueTask.FromResult(record.Status == "Completed"),
                DataTableErrors.ExportNotReady(),
                cancellationToken)
            .EnsureAsync(
                (record, _) => ValueTask.FromResult(record.ExpiresAt is null || record.ExpiresAt >= DateTime.UtcNow),
                DataTableErrors.ExportNotFound(),
                cancellationToken)
            .BindAsync(
                async (record, token) => await fileStorage.OpenReadAsync(
                    record.FilePath,
                    record.FileName,
                    token),
                cancellationToken);

        return result.ToRequestResult();
    }
}
