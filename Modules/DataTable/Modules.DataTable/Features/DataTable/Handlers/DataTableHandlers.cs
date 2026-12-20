using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="GetDataTableConfigQuery"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableConfigQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableConfigQuery, DataTableConfigResponseDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableConfigResponseDto, RequestError>> Handle(
        GetDataTableConfigQuery request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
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
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class SaveDataTableConfigCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<SaveDataTableConfigCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<Unit, RequestError>> Handle(
        SaveDataTableConfigCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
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
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class ResetDataTableConfigCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<ResetDataTableConfigCommand, Unit>
{
    /// <inheritdoc />
    public async Task<Result<Unit, RequestError>> Handle(
        ResetDataTableConfigCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.TableKey))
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

/// <summary>Handles <see cref="GetDataTableDataQuery"/> through the validated provider path.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class GetDataTableDataQueryHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<GetDataTableDataQuery, DataResponseDto<Dictionary<string, object>>>
{
    /// <inheritdoc />
    public async Task<Result<DataResponseDto<Dictionary<string, object>>, RequestError>> Handle(
        GetDataTableDataQuery request,
        CancellationToken cancellationToken)
    {
        if (providerRegistry.Resolve(request.TableKey) is null)
        {
            return Result<DataResponseDto<Dictionary<string, object>>>
                .Failure(DataTableErrors.TableNotFound(request.TableKey))
                .ToRequestResult();
        }

        var definitionResult = await repository.GetDefinitionAsync(request.TableKey, cancellationToken);

        return await definitionResult.Match(
            async definition =>
            {
                if (definition.Columns.Count == 0)
                {
                    return Result<DataResponseDto<Dictionary<string, object>>>
                        .Failure(DataTableErrors.TableNotFound(request.TableKey))
                        .ToRequestResult();
                }

                var translated = TranslateLegacyRequest(request.Request, definition);
                var gridResult = await DataTableGridQueryExecutor.ExecuteAsync(
                    repository,
                    providerRegistry,
                    request.TableKey,
                    translated,
                    cancellationToken);

                return gridResult.Match(
                    page => Result<DataResponseDto<Dictionary<string, object>>>
                        .Success(new DataResponseDto<Dictionary<string, object>>
                        {
                            Data = page.Items.ToList(),
                            Total = page.TotalCount,
                            Page = page.Page,
                            PageSize = page.PageSize
                        })
                        .ToRequestResult(),
                    error => Result<DataResponseDto<Dictionary<string, object>>>
                        .Failure(error)
                        .ToRequestResult());
            },
            error => Task.FromResult(
                Result<DataResponseDto<Dictionary<string, object>>>.Failure(error).ToRequestResult()));
    }

    private static DataTableQueryRequestDto TranslateLegacyRequest(
        DataTableRequestDto request,
        DataTableDefinitionDto definition)
    {
        var columns = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);
        var sorting = new List<DataTableSortDto>();
        if (!string.IsNullOrWhiteSpace(request.Sort))
        {
            sorting.Add(new DataTableSortDto
            {
                Id = request.Sort,
                Desc = string.Equals(request.Direction, "desc", StringComparison.OrdinalIgnoreCase)
            });
        }

        var filters = new List<DataTableFilterDto>();
        foreach (var (key, value) in request.Filters)
        {
            var column = columns.GetValueOrDefault(key);
            var isText = column is not null
                && string.Equals(column.DataType, "string", StringComparison.OrdinalIgnoreCase);

            filters.Add(new DataTableFilterDto
            {
                Id = key,
                Operator = isText ? "contains" : "equals",
                Value = ToElement(value)
            });
        }

        return new DataTableQueryRequestDto
        {
            Page = request.Page,
            PageSize = request.PageSize,
            Search = null,
            Sorting = sorting,
            Filters = filters
        };
    }

    private static JsonElement? ToElement(object? value) => value switch
    {
        null => null,
        JsonElement element => element,
        _ => JsonSerializer.SerializeToElement(value)
    };
}

/// <summary>Handles <see cref="CreateDataTableExportCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
public sealed class CreateDataTableExportCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry)
    : IRequestHandler<CreateDataTableExportCommand, DataTableExportResponseDto>
{
    /// <inheritdoc />
    public async Task<Result<DataTableExportResponseDto, RequestError>> Handle(
        CreateDataTableExportCommand request,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(request.Request.TableKey))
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
