using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Access checks for views: readable when owned or shared with the user; mutated only by the owner.</summary>
internal static class DataTableViewOwnership
{
    public static async Task<Result<DataTableViewDto>> LoadAccessibleAsync(
        IDataTableRepository repository,
        string tableKey,
        int userId,
        int id,
        CancellationToken cancellationToken)
    {
        var viewResult = await repository.GetUserViewByIdAsync(userId, id, cancellationToken);

        return viewResult.Ensure(
            view => string.Equals(view.TableKey, tableKey, StringComparison.OrdinalIgnoreCase),
            DataTableErrors.ViewNotFound());
    }

    public static async Task<Result<DataTableViewDto>> LoadOwnedAsync(
        IDataTableRepository repository,
        string tableKey,
        int userId,
        int id,
        CancellationToken cancellationToken) =>
        (await LoadAccessibleAsync(repository, tableKey, userId, id, cancellationToken))
            .Ensure(view => view.IsOwner, DataTableErrors.ViewNotFound());
}

/// <summary>Handles <see cref="GetDataTableViewsQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableViewsQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<GetDataTableViewsQuery, List<DataTableViewDto>>
{
    /// <inheritdoc />
    public async ValueTask<Result<List<DataTableViewDto>, RequestError>> Handle(
        GetDataTableViewsQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<List<DataTableViewDto>>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.List,null,null,cancellationToken)).ToRequestResult();
        }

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
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<GetDataTableViewQuery, DataTableViewDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableViewDto, RequestError>> Handle(
        GetDataTableViewQuery request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableViewDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.Get,request.Id,null,cancellationToken)).Ensure(views => views.Count == 1, () => DataTableErrors.ViewNotFound()).Map(views => views[0]).ToRequestResult();
        }

        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var accessible = await DataTableViewOwnership.LoadAccessibleAsync(
            repository,
            request.TableKey,
            request.UserId,
            request.Id,
            cancellationToken);

        return accessible.ToRequestResult();
    }
}

/// <summary>Handles <see cref="CreateDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class CreateDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<CreateDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableViewDto, RequestError>> Handle(
        CreateDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableViewDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.Create,null,request.Request,cancellationToken)).Ensure(views => views.Count == 1, () => DataTableErrors.ViewNotFound()).Map(views => views[0]).ToRequestResult();
        }

        var result = await Result<SaveDataTableViewRequestDto?>.Success(request.Request)
            .Ensure(_ => providerRegistry.IsRegistered(request.TableKey), () => DataTableErrors.TableNotFound(request.TableKey))
            .RequireValue(() => DataTableErrors.InvalidViewConfiguration())
            .Ensure(payload => payload.Configuration is not null, () => DataTableErrors.InvalidViewConfiguration())
            .Match(async payload =>
            {
                var configuration = payload.Configuration!;
                return await repository.GetDefinitionAsync(request.TableKey, cancellationToken)
                    .EnsureAsync(
                        (definition, _) => ValueTask.FromResult(definition.Columns.Count > 0),
                        DataTableErrors.TableNotFound(request.TableKey),
                        cancellationToken)
                    .BindAsync(
                        (definition, _) => ValidateConfiguration(configuration, definition),
                        cancellationToken)
                    .BindAsync(
                        (_, token) => CreateAsync(request.UserId, request.TableKey, payload, configuration, token),
                        cancellationToken);
            }, error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));

        return result.ToRequestResult();
    }

    private static ValueTask<Result<DataTableDefinitionDto>> ValidateConfiguration(
        DataTableViewConfigurationDto configuration,
        DataTableDefinitionDto definition) =>
        ValueTask.FromResult(
            DataTableViewRules.Validate(configuration, definition) is Error error
                ? Result<DataTableDefinitionDto>.Failure(error)
                : Result<DataTableDefinitionDto>.Success(definition));

    private async ValueTask<Result<DataTableViewDto>> CreateAsync(
        int userId,
        string tableKey,
        SaveDataTableViewRequestDto payload,
        DataTableViewConfigurationDto configuration,
        CancellationToken cancellationToken) =>
        await repository.CreateUserViewAsync(
            userId,
            tableKey,
            payload.Name,
            payload.Description,
            configuration,
            isDefault: false,
            isShared: payload.IsShared,
            cancellationToken);
}

/// <summary>Handles <see cref="UpdateDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class UpdateDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<UpdateDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableViewDto, RequestError>> Handle(
        UpdateDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableViewDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.Update,request.Id,request.Request,cancellationToken)).Ensure(views => views.Count == 1, () => DataTableErrors.ViewNotFound()).Map(views => views[0]).ToRequestResult();
        }

        var result = await Result<SaveDataTableViewRequestDto?>.Success(request.Request)
            .Ensure(_ => providerRegistry.IsRegistered(request.TableKey), () => DataTableErrors.TableNotFound(request.TableKey))
            .RequireValue(() => DataTableErrors.InvalidViewConfiguration())
            .Ensure(payload => payload.Configuration is not null, () => DataTableErrors.InvalidViewConfiguration())
            .Match(async payload =>
            {
                var configuration = payload.Configuration!;
                return await DataTableViewOwnership.LoadOwnedAsync(
                        repository,
                        request.TableKey,
                        request.UserId,
                        request.Id,
                        cancellationToken)
                    .BindAsync(
                        async (_, token) => await repository.GetDefinitionAsync(request.TableKey, token),
                        cancellationToken)
                    .EnsureAsync(
                        (definition, _) => ValueTask.FromResult(definition.Columns.Count > 0),
                        DataTableErrors.TableNotFound(request.TableKey),
                        cancellationToken)
                    .BindAsync(
                        (definition, _) => ValidateConfiguration(configuration, definition),
                        cancellationToken)
                    .BindAsync(
                        (_, token) => UpdateAsync(request.UserId, request.Id, payload, configuration, token),
                        cancellationToken);
            }, error => Task.FromResult(Result<DataTableViewDto>.Failure(error)));

        return result.ToRequestResult();
    }

    private static ValueTask<Result<DataTableDefinitionDto>> ValidateConfiguration(
        DataTableViewConfigurationDto configuration,
        DataTableDefinitionDto definition) =>
        ValueTask.FromResult(
            DataTableViewRules.Validate(configuration, definition) is Error error
                ? Result<DataTableDefinitionDto>.Failure(error)
                : Result<DataTableDefinitionDto>.Success(definition));

    private async ValueTask<Result<DataTableViewDto>> UpdateAsync(
        int userId,
        int id,
        SaveDataTableViewRequestDto payload,
        DataTableViewConfigurationDto configuration,
        CancellationToken cancellationToken) =>
        await repository.UpdateUserViewAsync(
            userId,
            id,
            payload.Name,
            payload.Description,
            configuration,
            payload.IsShared,
            cancellationToken);
}

/// <summary>Handles <see cref="DeleteDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class DeleteDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<DeleteDataTableViewCommand, Unit>
{
    /// <inheritdoc />
    public async ValueTask<Result<Unit, RequestError>> Handle(
        DeleteDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<Unit>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.Delete,request.Id,null,cancellationToken)).Map(_=>Unit.Value).ToRequestResult();
        }

        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result.Failure(DataTableErrors.TableNotFound(request.TableKey)).ToUnitRequestResult();
        }

        var result = await DataTableViewOwnership.LoadOwnedAsync(
                repository,
                request.TableKey,
                request.UserId,
                request.Id,
                cancellationToken)
            .BindAsync(
                (_, token) => DeleteAsync(request.UserId, request.Id, token),
                cancellationToken);

        return result.ToRequestResult();
    }

    private async ValueTask<Result<Unit>> DeleteAsync(int userId, int id, CancellationToken cancellationToken)
    {
        var result = await repository.DeleteUserViewAsync(userId, id, cancellationToken);
        return result.Map(static () => Unit.Value);
    }
}

/// <summary>Handles <see cref="SetDefaultDataTableViewCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class SetDefaultDataTableViewCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry, LabRequestGridService? scoped = null)
    : IRequestHandler<SetDefaultDataTableViewCommand, DataTableViewDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTableViewDto, RequestError>> Handle(
        SetDefaultDataTableViewCommand request,
        CancellationToken cancellationToken)
    {
        if (request.OrganizationScope is { } scope)
        {
            if (scoped is null || scope.OrganizationId<=0 || scope.ActorUserId<=0 || scope.ActorUserId!=request.UserId)
                return Result<DataTableViewDto>.Failure(LabRequestGridErrors.Forbidden()).ToRequestResult();
            return (await scoped.ViewsAsync(scope.OrganizationId,scope.ActorUserId,request.TableKey,GridViewOperation.Default,request.Id,null,cancellationToken)).Ensure(views => views.Count == 1, () => DataTableErrors.ViewNotFound()).Map(views => views[0]).ToRequestResult();
        }

        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTableViewDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await DataTableViewOwnership.LoadOwnedAsync(
                repository,
                request.TableKey,
                request.UserId,
                request.Id,
                cancellationToken)
            .BindAsync(
                async (_, token) => await repository.SetDefaultUserViewAsync(request.UserId, request.Id, token),
                cancellationToken);

        return result.ToRequestResult();
    }
}
