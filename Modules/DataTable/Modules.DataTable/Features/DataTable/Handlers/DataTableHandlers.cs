using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Policies;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableConfigQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="exposurePolicy">The allow-list of exposed table keys.</param>
public sealed class GetDataTableConfigQueryHandler(
    IDataTableRepository repository,
    ITableExposurePolicy exposurePolicy)
    : IRequestHandler<GetDataTableConfigQuery, DataTableConfigResponseDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableConfigResponseDto, RequestError>> Handle(
        GetDataTableConfigQuery request,
        CancellationToken cancellationToken)
    {
        if (!exposurePolicy.IsExposed(request.TableKey))
        {
            return Result<DataTableConfigResponseDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.GetTableConfigAsync(request.TableKey, request.UserId, cancellationToken);

        return result.ToRequestResult();
    }
}

/// <summary>Handles <see cref="SaveDataTableConfigCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="exposurePolicy">The allow-list of exposed table keys.</param>
public sealed class SaveDataTableConfigCommandHandler(
    IDataTableRepository repository,
    ITableExposurePolicy exposurePolicy)
    : IRequestHandler<SaveDataTableConfigCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<Unit, RequestError>> Handle(
        SaveDataTableConfigCommand request,
        CancellationToken cancellationToken)
    {
        if (!exposurePolicy.IsExposed(request.TableKey))
        {
            return Result.Failure(DataTableErrors.TableNotFound(request.TableKey)).ToUnitRequestResult();
        }

        var result = await repository.SaveUserConfigAsync(
            request.TableKey,
            request.UserId,
            request.Config,
            cancellationToken);

        return result.ToUnitRequestResult();
    }
}

/// <summary>Handles <see cref="ResetDataTableConfigCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="exposurePolicy">The allow-list of exposed table keys.</param>
public sealed class ResetDataTableConfigCommandHandler(
    IDataTableRepository repository,
    ITableExposurePolicy exposurePolicy)
    : IRequestHandler<ResetDataTableConfigCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<Unit, RequestError>> Handle(
        ResetDataTableConfigCommand request,
        CancellationToken cancellationToken)
    {
        if (!exposurePolicy.IsExposed(request.TableKey))
        {
            return Result.Failure(DataTableErrors.TableNotFound(request.TableKey)).ToUnitRequestResult();
        }

        var result = await repository.ResetUserConfigAsync(
            request.TableKey,
            request.UserId,
            cancellationToken);

        return result.ToUnitRequestResult();
    }
}

/// <summary>Handles <see cref="GetDataTableDataQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="exposurePolicy">The allow-list of exposed table keys.</param>
public sealed class GetDataTableDataQueryHandler(
    IDataTableRepository repository,
    ITableExposurePolicy exposurePolicy)
    : IRequestHandler<GetDataTableDataQuery, DataResponseDto<Dictionary<string, object>>>
{
    /// <inheritdoc />
    public async Task<Result<DataResponseDto<Dictionary<string, object>>, RequestError>> Handle(
        GetDataTableDataQuery request,
        CancellationToken cancellationToken)
    {
        if (!exposurePolicy.IsExposed(request.TableKey))
        {
            return Result<DataResponseDto<Dictionary<string, object>>>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.GetTableDataAsync(request.TableKey, request.Request, cancellationToken);

        return result.ToRequestResult();
    }
}

/// <summary>Handles <see cref="CreateDataTableExportCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="exposurePolicy">The allow-list of exposed table keys.</param>
public sealed class CreateDataTableExportCommandHandler(
    IDataTableRepository repository,
    ITableExposurePolicy exposurePolicy)
    : IRequestHandler<CreateDataTableExportCommand, DataTableExportResponseDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableExportResponseDto, RequestError>> Handle(
        CreateDataTableExportCommand request,
        CancellationToken cancellationToken)
    {
        if (!exposurePolicy.IsExposed(request.Request.TableKey))
        {
            return Result<DataTableExportResponseDto>
                .Failure(DataTableErrors.TableNotFound(request.Request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.CreateExportRequestAsync(
            request.UserId,
            request.Request,
            cancellationToken);

        return result.ToRequestResult();
    }
}
