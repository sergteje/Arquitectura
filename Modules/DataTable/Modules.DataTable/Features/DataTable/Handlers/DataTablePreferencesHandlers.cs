using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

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
    public async Task<Result<DataTablePreferencesResponseDto, RequestError>> Handle(
        GetDataTablePreferencesQuery request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTablePreferencesResponseDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var result = await repository.GetUserPreferencesAsync(request.UserId, request.TableKey, cancellationToken);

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
    public async Task<Result<DataTablePreferencesResponseDto, RequestError>> Handle(
        SaveDataTablePreferencesCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
        {
            return Result<DataTablePreferencesResponseDto>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        if (request.Request is null || request.Request.Preferences is null)
        {
            return Result<DataTablePreferencesResponseDto>
                .Failure(DataTableErrors.InvalidPreferences())
                .ToRequestResult();
        }

        var definitionResult = await repository.GetDefinitionAsync(request.TableKey, cancellationToken);

        return await definitionResult.Match(
            async definition =>
            {
                if (definition.Columns.Count == 0)
                {
                    return Result<DataTablePreferencesResponseDto>
                        .Failure(DataTableErrors.TableNotFound(request.TableKey))
                        .ToRequestResult();
                }

                var validationError = DataTablePreferencesRules.Validate(request.Request.Preferences, definition);
                if (validationError is Error error)
                {
                    return Result<DataTablePreferencesResponseDto>.Failure(error).ToRequestResult();
                }

                var saveResult = await repository.SaveUserPreferencesAsync(
                    request.UserId,
                    request.TableKey,
                    request.Request.SchemaVersion,
                    request.Request.ExpectedRevision,
                    request.Request.Preferences,
                    cancellationToken);

                return saveResult.ToRequestResult();
            },
            error => Task.FromResult(
                Result<DataTablePreferencesResponseDto>.Failure(error).ToRequestResult()));
    }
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
    public async Task<Result<Unit, RequestError>> Handle(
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
