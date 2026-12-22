using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTablePreferencesQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTablePreferencesQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTablePreferencesQuery, DataTablePreferencesResponseDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTablePreferencesResponseDto, RequestError>> Handle(
        GetDataTablePreferencesQuery request,
        CancellationToken cancellationToken)
    {
        var result = providerRegistry.IsRegistered(request.TableKey)
            ? await repository.GetUserPreferencesAsync(request.UserId, request.TableKey, cancellationToken)
            : Result<DataTablePreferencesResponseDto>.Failure(DataTableErrors.TableNotFound(request.TableKey));

        return result.ToRequestResult();
    }
}

/// <summary>Handles <see cref="SaveDataTablePreferencesCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class SaveDataTablePreferencesCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<SaveDataTablePreferencesCommand, DataTablePreferencesResponseDto>
{
    /// <inheritdoc />
    public async ValueTask<Result<DataTablePreferencesResponseDto, RequestError>> Handle(
        SaveDataTablePreferencesCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTablePreferencesResponseDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var payload = request.Request;
        if (payload is null || payload.Preferences is null)
        {
            return Result<DataTablePreferencesResponseDto>
                .Failure(DataTableErrors.InvalidPreferences())
                .ToRequestResult();
        }

        var preferences = payload.Preferences;
        var result = await repository.GetDefinitionAsync(request.TableKey, cancellationToken)
            .EnsureAsync(
                (definition, _) => ValueTask.FromResult(definition.Columns.Count > 0),
                DataTableErrors.TableNotFound(request.TableKey),
                cancellationToken)
            .BindAsync(
                (definition, _) => ValidatePreferences(preferences, definition),
                cancellationToken)
            .BindAsync(
                (_, token) => SaveAsync(request, payload, preferences, token),
                cancellationToken);

        return result.ToRequestResult();
    }

    private static ValueTask<Result<DataTableDefinitionDto>> ValidatePreferences(
        DataTablePreferencesDto preferences,
        DataTableDefinitionDto definition) =>
        ValueTask.FromResult(
            DataTablePreferencesRules.Validate(preferences, definition) is Error error
                ? Result<DataTableDefinitionDto>.Failure(error)
                : Result<DataTableDefinitionDto>.Success(definition));

    private async ValueTask<Result<DataTablePreferencesResponseDto>> SaveAsync(
        SaveDataTablePreferencesCommand request,
        SaveDataTablePreferencesRequestDto payload,
        DataTablePreferencesDto preferences,
        CancellationToken cancellationToken) =>
        await repository.SaveUserPreferencesAsync(
            request.UserId,
            request.TableKey,
            payload.SchemaVersion,
            payload.ExpectedRevision,
            preferences,
            cancellationToken);
}

/// <summary>Handles <see cref="DeleteDataTablePreferencesCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class DeleteDataTablePreferencesCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<DeleteDataTablePreferencesCommand, Unit>
{
    /// <inheritdoc />
    public async ValueTask<Result<Unit, RequestError>> Handle(
        DeleteDataTablePreferencesCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result.Failure(DataTableErrors.TableNotFound(request.TableKey)).ToUnitRequestResult();
        }

        var result = await repository.DeleteUserPreferencesAsync(
            request.UserId,
            request.TableKey,
            cancellationToken);

        return result.ToUnitRequestResult();
    }
}
