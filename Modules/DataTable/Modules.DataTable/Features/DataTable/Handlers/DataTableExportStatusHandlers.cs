using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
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
            record =>
            {
                var ready = record.Status == "Completed"
                    && !string.IsNullOrWhiteSpace(record.FilePath)
                    && (record.ExpiresAt is null || record.ExpiresAt >= DateTime.UtcNow);
                return Result<DataTableExportStatusDto>.Success(new DataTableExportStatusDto
                {
                    RequestId = record.RequestId,
                    Status = record.Status,
                    FileName = record.FileName,
                    DownloadUrl = ready
                        ? $"/api/datatable/exports/{record.RequestId}/download"
                        : null,
                    Error = record.ErrorMessage
                });
            },
            error => Result<DataTableExportStatusDto>.Failure(error)).ToRequestResult();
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
    public async Task<Result<DataTableExportDownload, RequestError>> Handle(
        GetDataTableExportDownloadQuery request,
        CancellationToken cancellationToken)
    {
        var recordResult = await repository.GetExportRequestAsync(
            request.UserId,
            request.RequestId,
            cancellationToken);

        return await recordResult.Match(
            async record =>
            {
                if (record.Status != "Completed")
                {
                    return Result<DataTableExportDownload>
                        .Failure(DataTableErrors.ExportNotReady())
                        .ToRequestResult();
                }

                if (record.ExpiresAt is not null && record.ExpiresAt < DateTime.UtcNow)
                {
                    return Result<DataTableExportDownload>
                        .Failure(DataTableErrors.ExportNotFound())
                        .ToRequestResult();
                }

                var download = await fileStorage.OpenReadAsync(
                    record.FilePath,
                    record.FileName,
                    cancellationToken);
                if (download is null)
                {
                    return Result<DataTableExportDownload>
                        .Failure(DataTableErrors.ExportNotFound())
                        .ToRequestResult();
                }

                return Result<DataTableExportDownload>.Success(download).ToRequestResult();
            },
            error => Task.FromResult(
                Result<DataTableExportDownload>.Failure(error).ToRequestResult()));
    }
}
