using System.Text.Json;
using BuildingBlocks.Abstractions.Mediator;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using Modules.DataTable.Jobs;
using Modules.DataTable.Persistence;
using Modules.DataTable.Providers;
using ResulTus;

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
    public async Task<Result<DataTableExportResponseDto, RequestError>> Handle(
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

        if (!providerRegistry.IsRegistered(exportRequest.TableKey))
        {
            return Result<DataTableExportResponseDto>
                .Failure(DataTableErrors.TableNotFound(exportRequest.TableKey))
                .ToRequestResult();
        }

        var definitionResult = await repository.GetDefinitionAsync(exportRequest.TableKey, cancellationToken);

        return await definitionResult.Match(
            async definition =>
            {
                if (definition.Columns.Count == 0)
                {
                    return Result<DataTableExportResponseDto>
                        .Failure(DataTableErrors.TableNotFound(exportRequest.TableKey))
                        .ToRequestResult();
                }

                if (!definition.Capabilities.Export)
                {
                    return Result<DataTableExportResponseDto>
                        .Failure(DataTableErrors.ExportNotSupported())
                        .ToRequestResult();
                }

                if (!TryBuildPayload(exportRequest, definition, out var payload, out var validationError))
                {
                    var failure = validationError is Error error
                        ? error
                        : DataTableErrors.InvalidTableRequest();
                    return Result<DataTableExportResponseDto>.Failure(failure).ToRequestResult();
                }

                var exportResult = await repository.CreateExportRequestAsync(
                    request.UserId,
                    exportRequest.TableKey,
                    payload,
                    cancellationToken);

                return exportResult.Match(
                    response =>
                    {
                        exportJobQueue.Enqueue(response.RequestId, request.UserId);
                        return Result<DataTableExportResponseDto>.Success(response).ToRequestResult();
                    },
                    error => Result<DataTableExportResponseDto>.Failure(error).ToRequestResult());
            },
            error => Task.FromResult(
                Result<DataTableExportResponseDto>.Failure(error).ToRequestResult()));
    }

    private static bool TryBuildPayload(
        DataTableExportRequestDto exportRequest,
        DataTableDefinitionDto definition,
        out ExportRequestPayload payload,
        out Error? validationError)
    {
        payload = null!;
        validationError = null;

        var isLegacy = !DataTableExportShapeRules.IsQueryShape(exportRequest);

        DataTableQueryRequestDto query;
        ExportRequestPayload builtPayload;

        if (isLegacy)
        {
            if (exportRequest.Filters is { } legacyFiltersCheck
                && legacyFiltersCheck.ValueKind is not (JsonValueKind.Object or JsonValueKind.Null or JsonValueKind.Undefined))
            {
                validationError = DataTableErrors.InvalidTableRequest();
                return false;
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
                FiltersJson: JsonSerializer.Serialize(query.Filters, JsonOptions),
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
                validationError = DataTableErrors.InvalidTableRequest();
                return false;
            }

            var rawFilters = exportRequest.Filters.Value;
            if (rawFilters.ValueKind != JsonValueKind.Array)
            {
                validationError = DataTableErrors.InvalidTableRequest();
                return false;
            }

            List<DataTableFilterDto> filters;
            try
            {
                filters = JsonSerializer.Deserialize<List<DataTableFilterDto>>(rawFilters.GetRawText(), JsonOptions) ?? [];
            }
            catch (JsonException)
            {
                validationError = DataTableErrors.InvalidTableRequest();
                return false;
            }

            query = new DataTableQueryRequestDto
            {
                Page = exportRequest.Page.Value,
                PageSize = exportRequest.PageSize.Value,
                Search = exportRequest.Search,
                Sorting = exportRequest.Sorting,
                Filters = filters
            };

            builtPayload = new ExportRequestPayload(
                FiltersJson: JsonSerializer.Serialize(query.Filters, JsonOptions),
                Search: query.Search,
                SortingJson: JsonSerializer.Serialize(query.Sorting, JsonOptions),
                Page: query.Page,
                PageSize: query.PageSize,
                AllFiltered: exportRequest.AllFiltered,
                SortColumn: null,
                SortDirection: null);
        }

        if ((query.Search is { Length: > DataTableLimits.MaxSearchLength })
            || query.Sorting.Count > DataTableLimits.MaxSorting
            || query.Filters.Count > DataTableLimits.MaxFilters)
        {
            validationError = DataTableErrors.InvalidTableRequest();
            return false;
        }

        if (DataTableQueryRules.Validate(query, definition) is Error error)
        {
            validationError = error;
            return false;
        }

        payload = builtPayload;
        return true;
    }
}
