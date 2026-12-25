using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;
using ResulTus.Extensions;

namespace Modules.DataTable.Features.DataTable.Handlers;

/// <summary>Handles <see cref="CreateDataTableExportCommand"/>.</summary>
/// <param name="repository">The data-table repository.</param>
/// <param name="providerRegistry">The registered grid data providers.</param>
/// <param name="exportJobQueue">The background export job queue.</param>
public sealed class CreateDataTableExportCommandHandler(
    IDataTableRepository repository,
    IGridDataProviderRegistry providerRegistry,
    IExportJobQueue exportJobQueue)
    : IRequestHandler<CreateDataTableExportCommand, DataTableExportResponseDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <inheritdoc />
    public async ValueTask<Result<DataTableExportResponseDto, RequestError>> Handle(
        CreateDataTableExportCommand request,
        CancellationToken cancellationToken)
    {
        var exportRequest = request.Request;
        if (exportRequest is null)
        {
            return Result<DataTableExportResponseDto>
                .Failure(DataTableErrors.InvalidTableRequest())
                .ToRequestResult();
        }

        var result = await LoadDefinitionAsync(exportRequest.TableKey, cancellationToken)
            .BindAsync(
                (definition, _) => ValueTask.FromResult(BuildPayload(exportRequest, definition)),
                cancellationToken)
            .BindAsync(
                (payload, token) => PersistAndEnqueueAsync(
                    request.UserId,
                    exportRequest.TableKey,
                    payload,
                    token),
                cancellationToken);

        return result.ToRequestResult();
    }

    private async ValueTask<Result<DataTableDefinitionDto>> LoadDefinitionAsync(
        string tableKey,
        CancellationToken cancellationToken)
    {
        if (!providerRegistry.IsRegistered(tableKey))
        {
            return Result<DataTableDefinitionDto>.Failure(DataTableErrors.TableNotFound(tableKey));
        }

        var definitionResult = await repository.GetDefinitionAsync(tableKey, cancellationToken);

        return definitionResult.Ensure(
            definition => definition.Columns.Count > 0,
            DataTableErrors.TableNotFound(tableKey));
    }

    private async ValueTask<Result<DataTableExportResponseDto>> PersistAndEnqueueAsync(
        int userId,
        string tableKey,
        ExportRequestPayload payload,
        CancellationToken cancellationToken)
    {
        var exportResult = await repository.CreateExportRequestAsync(
            userId,
            tableKey,
            payload,
            cancellationToken);

        if (!exportResult.TryGetValue(out var response) || response is null)
        {
            return exportResult;
        }

        try
        {
            exportJobQueue.Enqueue(response.RequestId, userId);
            return exportResult;
        }
        catch (Exception exception) when (exception is not OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            var completion = await repository.CompleteExportRequestAsync(response.RequestId, "Failed", null, null,
                DataTableErrors.ExportFailed().Message, cancellationToken);
            if (completion.TryGetError(out var completionError))
            {
                return Result<DataTableExportResponseDto>.Failure(completionError);
            }
            return Result<DataTableExportResponseDto>.Failure(DataTableErrors.ExportFailed());
        }
    }

    private static Result<ExportRequestPayload> BuildPayload(
        DataTableExportRequestDto exportRequest,
        DataTableDefinitionDto definition)
    {
        if (!definition.Capabilities.Export)
        {
            return Result<ExportRequestPayload>.Failure(DataTableErrors.ExportNotSupported());
        }

        var isLegacy = !DataTableExportShapeRules.IsQueryShape(exportRequest);

        DataTableQueryRequestDto query;
        ExportRequestPayload builtPayload;

        if (isLegacy)
        {
            if (exportRequest.Filters is { } legacyFiltersCheck
                && legacyFiltersCheck.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined))
            {
                return Result<ExportRequestPayload>.Failure(DataTableErrors.InvalidTableRequest());
            }

            var sorting = new List<DataTableSortDto>();
            if (!string.IsNullOrWhiteSpace(exportRequest.SortColumn))
            {
                sorting.Add(new DataTableSortDto
                {
                    Id = exportRequest.SortColumn,
                    Desc = string.Equals(exportRequest.SortDirection, "desc", StringComparison.OrdinalIgnoreCase)
                });
            }

            var columns = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);
            var filters = new List<DataTableFilterDto>();
            if (exportRequest.Filters is { } legacyFilters && legacyFilters.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in legacyFilters.EnumerateObject())
                {
                    var column = columns.GetValueOrDefault(property.Name);
                    var isText = column is not null
                        && string.Equals(column.DataType, "string", StringComparison.OrdinalIgnoreCase);

                    filters.Add(new DataTableFilterDto
                    {
                        Id = property.Name,
                        Operator = isText ? "contains" : "equals",
                        Value = property.Value.Clone()
                    });
                }
            }

            query = new DataTableQueryRequestDto
            {
                Page = 1,
                PageSize = definition.DefaultPageSize,
                Search = null,
                Sorting = sorting,
                Filters = filters
            };

            builtPayload = new ExportRequestPayload(
                FiltersJson: ExportFilterPayload.Write(query),
                Search: null,
                SortingJson: JsonSerializer.Serialize(query.Sorting, JsonOptions),
                Page: 1,
                PageSize: definition.DefaultPageSize,
                AllFiltered: true,
                SortColumn: exportRequest.SortColumn,
                SortDirection: exportRequest.SortDirection);
        }
        else
        {
            if (exportRequest.Page is null
                || exportRequest.PageSize is null
                || exportRequest.Sorting is null
                || exportRequest.Filters is null)
            {
                return Result<ExportRequestPayload>.Failure(DataTableErrors.InvalidTableRequest());
            }

            var rawFilters = exportRequest.Filters.Value;
            if (rawFilters.ValueKind != JsonValueKind.Array)
            {
                return Result<ExportRequestPayload>.Failure(DataTableErrors.InvalidTableRequest());
            }

            List<DataTableFilterDto> filters;
            try
            {
                filters = JsonSerializer.Deserialize<List<DataTableFilterDto>>(rawFilters.GetRawText(), JsonOptions) ?? [];
            }
            catch (JsonException)
            {
                return Result<ExportRequestPayload>.Failure(DataTableErrors.InvalidTableRequest());
            }

            query = new DataTableQueryRequestDto
            {
                Page = exportRequest.Page.Value,
                PageSize = exportRequest.PageSize.Value,
                Search = exportRequest.Search,
                Sorting = exportRequest.Sorting,
                Filters = filters,
                FilterGroup = exportRequest.FilterGroup
            };

            builtPayload = new ExportRequestPayload(
                FiltersJson: ExportFilterPayload.Write(query),
                Search: query.Search,
                SortingJson: JsonSerializer.Serialize(query.Sorting, JsonOptions),
                Page: query.Page,
                PageSize: query.PageSize,
                AllFiltered: exportRequest.AllFiltered,
                SortColumn: null,
                SortDirection: null);
        }

        if (query.Search is { Length: > DataTableLimits.MaxSearchLength }
            || query.Sorting.Count > DataTableLimits.MaxSorting
            || query.Filters.Count > DataTableLimits.MaxFilters)
        {
            return Result<ExportRequestPayload>.Failure(DataTableErrors.InvalidTableRequest());
        }

        if (DataTableQueryRules.Validate(query, definition) is Error error)
        {
            return Result<ExportRequestPayload>.Failure(error);
        }

        return Result<ExportRequestPayload>.Success(builtPayload);
    }
}
