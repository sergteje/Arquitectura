using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using Modules.DataTable.Scoped;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableExportStatusQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="timeProvider">The UTC clock used to evaluate export expiry after lookup.</param>
public sealed class GetDataTableExportStatusQueryHandler(IDataTableRepository repository, TimeProvider timeProvider,
    ILabRequestGridRepository? scopedRepository = null)
    : IRequestHandler<GetDataTableExportStatusQuery, DataTableExportStatusDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableExportStatusDto, RequestError>> Handle(
        GetDataTableExportStatusQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if(scopedRepository is null || scope.OrganizationId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableExportStatusDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            var scoped = await scopedRepository.GetExportAsync(scope.OrganizationId,scope.ActorUserId,request.RequestId,cancellationToken);
            return scoped.Map(record =>
            {
                var expected = ExpectedFileName(record);
                var ready = record.Status == "Completed" && record.ExpiresAt > timeProvider.GetUtcNow().UtcDateTime
                    && expected is not null && record.FileName == expected;
                return new DataTableExportStatusDto
                {
                    RequestId=record.RequestId,Status=record.Status,FileName=record.FileName,Error=record.ErrorMessage,
                    DownloadUrl=ready ? $"/api/organizations/{scope.OrganizationId}/datatable/exports/{record.RequestId}/download" : null,
                };
            }).ToRequestResult();
        }

        var result = await repository.GetExportRequestAsync(request.UserId, request.RequestId, cancellationToken);

        return result.Ensure(record => GridAccessPolicy.IsSharedTable(record.TableKey),
            DataTableErrors.ExportNotFound()).Map(record =>
        {
            var ready = record.Status == "Completed"
                && !string.IsNullOrWhiteSpace(record.FilePath)
                && (record.ExpiresAt is null || record.ExpiresAt >= timeProvider.GetUtcNow().UtcDateTime);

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

    internal static string? ExpectedFileName(ExportRequestRecord record) =>
        DataTableExportFormats.IsSupported(record.Format) ? $"{LabRequestGridPolicy.TableKey}-{record.RequestId:N}.{record.Format}" : null;
}

/// <summary>Handles <see cref="GetDataTableExportDownloadQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="fileStorage">The export file storage.</param>
/// <param name="timeProvider">The UTC clock used to evaluate export expiry after lookup.</param>
public sealed class GetDataTableExportDownloadQueryHandler(
    IDataTableRepository repository,
    IExportFileStorage fileStorage, TimeProvider timeProvider, ILabRequestGridRepository? scopedRepository = null)
    : IRequestHandler<GetDataTableExportDownloadQuery, DataTableExportDownload>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableExportDownload, RequestError>> Handle(
        GetDataTableExportDownloadQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if(scopedRepository is null || scope.OrganizationId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableExportDownload>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            var scoped=await scopedRepository.GetExportAsync(scope.OrganizationId,scope.ActorUserId,request.RequestId,cancellationToken)
                .BindAsync(async (record,ct) => await Result<ExportRequestRecord>.Success(record)
                    .Ensure(value => value.Status == "Completed", () => DataTableErrors.ExportNotReady())
                    .Map(value => (Record: value, Expected: GetDataTableExportStatusQueryHandler.ExpectedFileName(value)))
                    .Ensure(value => value.Record.ExpiresAt is not null && value.Record.ExpiresAt > timeProvider.GetUtcNow().UtcDateTime
                        && value.Expected is not null && value.Expected == value.Record.FileName, () => DataTableErrors.ExportNotFound())
                    .Match(value => fileStorage.OpenScopedReadAsync(value.Expected!, ct),
                        error => Task.FromResult(Result<DataTableExportDownload>.Failure(error))), cancellationToken);
            return scoped.ToRequestResult();
        }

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
                (record, _) => ValueTask.FromResult(record.ExpiresAt is null || record.ExpiresAt >= timeProvider.GetUtcNow().UtcDateTime),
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
