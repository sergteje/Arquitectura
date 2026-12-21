using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Shared ownership check: the view must belong to the user and to the routed table.</summary>
internal static class DataTableViewOwnership
{
    public static async Task<Result<DataTableViewDto>> LoadOwnedAsync(
        IDataTableRepository repository,
        string tableKey,
        int userId,
        int id,
        CancellationToken cancellationToken)
    {
        var viewResult = await repository.GetUserViewByIdAsync(userId, id, cancellationToken);

        return await viewResult.Match(
            view => Task.FromResult(string.Equals(view.TableKey, tableKey, StringComparison.OrdinalIgnoreCase)
                ? Result<DataTableViewDto>.Success(view)
                : Result<DataTableViewDto>.Failure(DataTableErrors.ViewNotFound())),
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));
    }
}

/// <summary>Handles <see cref="GetDataTableViewsQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableViewsQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableViewsQuery, List<DataTableViewDto>>
{
    /// <inheritdoc />
    public async Task<Result<List<DataTableViewDto>, RequestError>> Handle(
        GetDataTableViewsQuery request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<List<DataTableViewDto>>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.GetUserViewsAsync(request.UserId, request.TableKey, cancellationToken);

        return result.ToRequestResult();
    }
}

/// <summary>Handles <see cref="GetDataTableViewQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableViewQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableViewQuery, DataTableViewDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableViewDto, RequestError>> Handle(
        GetDataTableViewQuery request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var owned = await DataTableViewOwnership.LoadOwnedAsync(
            repository,
            request.TableKey,
            request.UserId,
            request.Id,
            cancellationToken);

        return owned.ToRequestResult();
    }
}

/// <summary>Handles <see cref="CreateDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class CreateDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<CreateDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableViewDto, RequestError>> Handle(
        CreateDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var payload = request.Request;
        if (payload is null || payload.Configuration is null)
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.InvalidViewConfiguration())
                .ToRequestResult();
        }

        if (payload.IsShared)
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.ViewSharingNotSupported())
                .ToRequestResult();
        }

        var definitionResult = await repository.GetDefinitionAsync(request.TableKey, cancellationToken);

        return await definitionResult.Match(
            async definition =>
            {
                if (definition.Columns.Count == 0)
                {
                    return Result<DataTableViewDto>
                        .Failure(DataTableErrors.TableNotFound(request.TableKey))
                        .ToRequestResult();
                }

                var validationError = DataTableViewRules.Validate(payload.Configuration, definition);
                if (validationError is Error error)
                {
                    return Result<DataTableViewDto>.Failure(error).ToRequestResult();
                }

                var result = await repository.CreateUserViewAsync(
                    request.UserId,
                    request.TableKey,
                    payload.Name,
                    payload.Description,
                    payload.Configuration,
                    isDefault: false,
                    cancellationToken);

                return result.ToRequestResult();
            },
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error).ToRequestResult()));
    }
}

/// <summary>Handles <see cref="UpdateDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class UpdateDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<UpdateDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableViewDto, RequestError>> Handle(
        UpdateDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var payload = request.Request;
        if (payload is null || payload.Configuration is null)
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.InvalidViewConfiguration())
                .ToRequestResult();
        }

        if (payload.IsShared)
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.ViewSharingNotSupported())
                .ToRequestResult();
        }

        var ownedResult = await DataTableViewOwnership.LoadOwnedAsync(
            repository,
            request.TableKey,
            request.UserId,
            request.Id,
            cancellationToken);

        return await ownedResult.Match(
            async _ =>
            {
                var definitionResult = await repository.GetDefinitionAsync(request.TableKey, cancellationToken);

                return await definitionResult.Match(
                    async definition =>
                    {
                        if (definition.Columns.Count == 0)
                        {
                            return Result<DataTableViewDto>
                                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                                .ToRequestResult();
                        }

                        var validationError = DataTableViewRules.Validate(payload.Configuration, definition);
                        if (validationError is Error error)
                        {
                            return Result<DataTableViewDto>.Failure(error).ToRequestResult();
                        }

                        var result = await repository.UpdateUserViewAsync(
                            request.UserId,
                            request.Id,
                            payload.Name,
                            payload.Description,
                            payload.Configuration,
                            cancellationToken);

                        return result.ToRequestResult();
                    },
                    error => Task.FromResult(Result<DataTableViewDto>.Failure(error).ToRequestResult()));
            },
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error).ToRequestResult()));
    }
}

/// <summary>Handles <see cref="DeleteDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class DeleteDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<DeleteDataTableViewCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<Unit, RequestError>> Handle(
        DeleteDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result.Failure(DataTableErrors.TableNotFound(request.TableKey)).ToUnitRequestResult();
        }

        var owned = await DataTableViewOwnership.LoadOwnedAsync(
            repository,
            request.TableKey,
            request.UserId,
            request.Id,
            cancellationToken);

        return await owned.Match(
            async _ => (await repository.DeleteUserViewAsync(request.UserId, request.Id, cancellationToken))
                .ToUnitRequestResult(),
            error => Task.FromResult(Result.Failure(error).ToUnitRequestResult()));
    }
}

/// <summary>Handles <see cref="SetDefaultDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class SetDefaultDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<SetDefaultDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableViewDto, RequestError>> Handle(
        SetDefaultDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var owned = await DataTableViewOwnership.LoadOwnedAsync(
            repository,
            request.TableKey,
            request.UserId,
            request.Id,
            cancellationToken);

        return await owned.Match(
            async _ => (await repository.SetDefaultUserViewAsync(request.UserId, request.Id, cancellationToken))
                .ToRequestResult(),
            error => Task.FromResult(Result<DataTableViewDto>.Failure(error).ToRequestResult()));
    }
}
