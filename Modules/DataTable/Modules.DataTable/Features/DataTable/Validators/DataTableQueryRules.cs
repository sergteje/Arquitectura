using System.Globalization;
using System.Text.Json;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Providers;
using Modules.DataTable.Scoped;
using ResulTus;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>
/// Definition-aware validation for grid data requests: paging, capabilities, sortable/filterable columns,
/// allowed operators and value shapes per data type.
/// </summary>
public static class DataTableQueryRules
{
    /// <summary>Validates a request against the resolved definition.</summary>
    /// <param name="request">The grid request to validate.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A validation error, or <c>null</c> when the request is valid.</returns>
    public static Error? Validate(DataTableQueryRequestDto request, DataTableDefinitionDto definition, LabRequestGridAccessMask? scopedAccess = null)
    {
        if (string.Equals(definition.TableKey, LabRequestGridPolicy.TableKey, StringComparison.OrdinalIgnoreCase)
            && (scopedAccess is not { } mask || !LabRequestGridPolicy.IsValid(mask)
                || definition.Columns.Any(column => !LabRequestGridPolicy.IsColumnAllowed(mask, column.Key))))
            return DataTableErrors.TableNotFound(definition.TableKey);
        if (request.Sorting is null || request.Filters is null)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        if (request.Page < 1)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        if (request.PageSize < 1 || request.PageSize > definition.MaxPageSize)
        {
            return DataTableErrors.PageSizeOutOfRange(definition.MaxPageSize);
        }

        if (!string.IsNullOrWhiteSpace(request.Search) && !definition.Capabilities.GlobalSearch)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        var groupError = ValidateGroupBy(request.GroupBy, definition);
        if (groupError is Error groupFailure)
        {
            return groupFailure;
        }

        var sortingError = ValidateSorting(request.Sorting, definition, request.GroupBy);
        if (sortingError is Error sortFailure)
        {
            return sortFailure;
        }

        return ValidateGroupPath(request, definition, scopedAccess)
            ?? ValidateFilters(request.Filters, definition, request.FilterGroup);
    }

    private static Error? ValidateGroupPath(DataTableQueryRequestDto request, DataTableDefinitionDto definition, LabRequestGridAccessMask? scopedAccess)
    {
        if (request.GroupPath is null)
        {
            return null;
        }

        if (request.GroupBy is { Count: > 0 }
            || request.GroupPath.Count is < 1 or > DataTableLimits.MaxGroupBy)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in request.GroupPath)
        {
            if (key is null || string.IsNullOrWhiteSpace(key.Id)
                || !seen.Add(key.Id)
                || !(scopedAccess is { } mask && string.Equals(definition.TableKey, LabRequestGridPolicy.TableKey, StringComparison.OrdinalIgnoreCase)
                    ? LabRequestGridPolicy.IsColumnAllowed(mask, key.Id)
                    : GridAccessPolicy.IsSharedColumn(definition.TableKey, key.Id)))
            {
                return DataTableErrors.InvalidTableRequest();
            }

            var column = definition.Columns.FirstOrDefault(candidate =>
                string.Equals(candidate.Key, key.Id, StringComparison.OrdinalIgnoreCase));
            if (column is null)
            {
                return DataTableErrors.InvalidGroupColumn(key.Id);
            }

            if (key.Value.ValueKind != JsonValueKind.Null && !IsScalarForType(column.DataType, key.Value))
            {
                return DataTableErrors.InvalidFilterValue(column.Key);
            }
        }

        return null;
    }

    /// <summary>Validates the ordered group columns against the resolved definition.</summary>
    /// <param name="groupBy">The requested ordered group column keys.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A validation error, or <c>null</c> when valid.</returns>
    internal static Error? ValidateGroupBy(IReadOnlyList<string>? groupBy, DataTableDefinitionDto definition)
    {
        if (groupBy is null || groupBy.Count == 0)
        {
            return null;
        }

        if (groupBy.Count > DataTableLimits.MaxGroupBy)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in groupBy)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return DataTableErrors.InvalidGroupColumn(raw ?? string.Empty);
            }

            var column = definition.Columns.FirstOrDefault(
                candidate => string.Equals(candidate.Key, raw.Trim(), StringComparison.OrdinalIgnoreCase));

            if (column is null)
            {
                return DataTableErrors.InvalidGroupColumn(raw.Trim());
            }

            if (!seen.Add(column.Key))
            {
                return DataTableErrors.InvalidTableRequest();
            }
        }

        return null;
    }

    /// <summary>Validates sort entries against the resolved definition.</summary>
    /// <param name="sorting">The sort entries.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <param name="groupBy">The optional ordered grouped column keys.</param>
    /// <returns>A validation error, or <c>null</c> when valid.</returns>
    internal static Error? ValidateSorting(
        IReadOnlyList<DataTableSortDto> sorting,
        DataTableDefinitionDto definition,
        IReadOnlyList<string>? groupBy = null)
    {
        var columns = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);
        var sortIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var sort in sorting)
        {
            if (sort is null)
            {
                return DataTableErrors.InvalidTableRequest();
            }

            if (string.IsNullOrWhiteSpace(sort.Id)
                || !columns.TryGetValue(sort.Id, out var sortColumn)
                || !sortColumn.Sortable)
            {
                return DataTableErrors.InvalidSortColumn(sort.Id ?? string.Empty);
            }

            if (!sortIds.Add(sort.Id))
            {
                return DataTableErrors.InvalidTableRequest();
            }

            if (groupBy is { Count: > 0 }
                && !groupBy.Contains(sort.Id, StringComparer.OrdinalIgnoreCase))
            {
                return DataTableErrors.InvalidSortColumn(sort.Id);
            }
        }

        return null;
    }

    /// <summary>Validates filter entries against the resolved definition.</summary>
    /// <param name="filters">The filter entries.</param>
    /// <param name="definition">The resolved table definition.</param>
    /// <returns>A validation error, or <c>null</c> when valid.</returns>
    /// <param name="group">The optional nested filter group.</param>
    internal static Error? ValidateFilters(
        IReadOnlyList<DataTableFilterDto> filters,
        DataTableDefinitionDto definition,
        DataTableFilterGroupDto? group = null)
    {
        if (filters.Count > DataTableLimits.MaxFilters)
        {
            return DataTableErrors.InvalidTableRequest();
        }

        IReadOnlyList<DataTableFilterDto> allFilters = filters;
        if (group is not null)
        {
            var combined = new List<DataTableFilterDto>(filters);
            var remainingGroups = DataTableLimits.MaxFilterGroups;
            if (!TryAddGroupFilters(group, 1, combined, ref remainingGroups))
            {
                return DataTableErrors.InvalidTableRequest();
            }

            allFilters = combined;
        }

        var columns = definition.Columns.ToDictionary(column => column.Key, StringComparer.OrdinalIgnoreCase);

        var remainingBudget = DataTableLimits.MaxFilterValueBudget;
        foreach (var filter in allFilters)
        {
            if (filter is null)
            {
                return DataTableErrors.InvalidTableRequest();
            }

            if (string.IsNullOrWhiteSpace(filter.Id)
                || !columns.TryGetValue(filter.Id, out var filterColumn)
                || !filterColumn.Filterable)
            {
                return DataTableErrors.InvalidFilterColumn(filter.Id ?? string.Empty);
            }

            if (string.IsNullOrWhiteSpace(filter.Operator)
                || !filterColumn.AllowedOperators.Contains(filter.Operator, StringComparer.OrdinalIgnoreCase))
            {
                return DataTableErrors.InvalidFilterOperator(filterColumn.Key, filter.Operator ?? string.Empty);
            }

            if (filter.Value is JsonElement { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } value)
            {
                remainingBudget -= value.GetRawText().Length;
                if (remainingBudget < 0)
                {
                    return DataTableErrors.InvalidFilterValue(filterColumn.Key);
                }
            }

            if (!IsValidValue(filterColumn.DataType, filter.Operator, filter.Value))
            {
                return DataTableErrors.InvalidFilterValue(filterColumn.Key);
            }
        }

        return null;
    }

    private static bool TryAddGroupFilters(
        DataTableFilterGroupDto? group,
        int depth,
        List<DataTableFilterDto> filters,
        ref int remainingGroups)
    {
        if (depth > DataTableLimits.MaxFilterGroupDepth
            || remainingGroups == 0
            || group is null
            || group.Operator is not ("and" or "or")
            || group.Filters is null
            || group.Groups is null
            || (group.Filters.Count == 0 && group.Groups.Count == 0)
            || group.Filters.Count > DataTableLimits.MaxFilters - filters.Count
            || group.Groups.Count >= remainingGroups)
        {
            return false;
        }

        remainingGroups--;
        filters.AddRange(group.Filters);
        foreach (var child in group.Groups)
        {
            if (!TryAddGroupFilters(child, depth + 1, filters, ref remainingGroups))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidValue(string dataType, string operatorId, JsonElement? value)
    {
        var normalizedOperator = operatorId.ToLowerInvariant();
        if (normalizedOperator is "isempty" or "isnotempty" or "istoday" or "isthismonth" or "istrue" or "isfalse")
        {
            return value is null || value.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;
        }

        if (value is null || value.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return false;
        }

        var element = value.Value;
        return normalizedOperator switch
        {
            "between" => IsArray(element, 2, item => IsScalarForType(dataType, item)),
            "in" or "notin" => IsArray(element, null, item => IsScalarForType(dataType, item), minimumLength: 1),
            _ => IsScalarForType(dataType, element)
        };
    }

    private static bool IsArray(
        JsonElement element,
        int? exactLength,
        Func<JsonElement, bool> predicate,
        int minimumLength = 0)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var length = element.GetArrayLength();
        if (exactLength is not null && length != exactLength)
        {
            return false;
        }

        if (length < minimumLength || length > DataTableLimits.MaxFilterArrayLength)
        {
            return false;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (!predicate(item))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsScalarForType(string dataType, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String
            && value.GetString()!.Length > DataTableLimits.MaxFilterStringLength)
        {
            return false;
        }

        if (value.ValueKind == JsonValueKind.Number
            && (value.GetRawText().Length > 100 || !value.TryGetDecimal(out _)))
        {
            return false;
        }

        return dataType.ToLowerInvariant() switch
        {
            "string" or "enum" or "status" => value.ValueKind == JsonValueKind.String,
            "integer" or "decimal" or "number" or "currency" or "percentage" => value.ValueKind == JsonValueKind.Number,
            "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "date" or "datetime" => value.ValueKind == JsonValueKind.String
                && DateTime.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out _),
            "time" => value.ValueKind == JsonValueKind.String
                && TimeOnly.TryParse(value.GetString(), CultureInfo.InvariantCulture, out _),
            "custom" => value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False,
            _ => false
        };
    }
}
