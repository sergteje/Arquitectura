using System.Globalization;
using System.Text.Json;
using Modules.DataTable.Contracts;
using Modules.DataTable.Errors;
using Modules.DataTable.Features.DataTable.Validators;
using ResulTus;

namespace Modules.DataTable.Scoped;

/// <summary>Definition-aware rules plus exact opaque BIGINT identity validation for the neutral dataset.</summary>
public static class LabRequestGridQueryRules
{
    public static Error? Validate(DataTableQueryRequestDto request, DataTableDefinitionDto definition, LabRequestGridAccess access)
    {
        if (access.OrganizationId <= 0 || access.ActorUserId <= 0 || !LabRequestGridPolicy.IsValid(access.Required)
            || !string.Equals(LabRequestGridPolicy.TableKey, definition.TableKey, StringComparison.OrdinalIgnoreCase)
            || definition.Columns.Count == 0
            || definition.Columns.Any(column => !LabRequestGridPolicy.IsColumnAllowed(access.Required, column.Key)))
            return LabRequestGridErrors.Forbidden();

        var error = DataTableQueryRules.Validate(request, definition, access.Required);
        return error ?? ValidateIdentity(request);
    }

    /// <summary>Used after ordinary query validation bounds the group/filter tree.</summary>
    internal static Error? ValidateIdentity(DataTableQueryRequestDto request)
    {
        foreach (var filter in EnumerateFilters(request))
        {
            if (!string.Equals(filter.Id, "Id", StringComparison.OrdinalIgnoreCase)) continue;
            if (filter.Value is not { } value)
                return DataTableErrors.InvalidFilterValue("Id");
            if (string.Equals(filter.Operator, "equals", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsCanonicalIdentity(value)) return DataTableErrors.InvalidFilterValue("Id");
            }
            else if (string.Equals(filter.Operator, "in", StringComparison.OrdinalIgnoreCase))
            {
                if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(item => !IsCanonicalIdentity(item)))
                    return DataTableErrors.InvalidFilterValue("Id");
            }
            else
                return DataTableErrors.InvalidFilterOperator("Id", filter.Operator);
        }

        if (request.GroupPath is not null)
            foreach (var key in request.GroupPath)
                if (string.Equals(key.Id, "Id", StringComparison.OrdinalIgnoreCase) && !IsCanonicalIdentity(key.Value))
                    return DataTableErrors.InvalidFilterValue("Id");
        return null;
    }

    public static bool IsCanonicalIdentity(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
        && id > 0 && value == id.ToString(CultureInfo.InvariantCulture);

    private static bool IsCanonicalIdentity(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && IsCanonicalIdentity(value.GetString());

    private static IEnumerable<DataTableFilterDto> EnumerateFilters(DataTableQueryRequestDto request)
    {
        foreach (var filter in request.Filters) yield return filter;
        if (request.FilterGroup is not null)
            foreach (var filter in EnumerateGroup(request.FilterGroup)) yield return filter;
    }

    private static IEnumerable<DataTableFilterDto> EnumerateGroup(DataTableFilterGroupDto group)
    {
        foreach (var filter in group.Filters) yield return filter;
        foreach (var child in group.Groups)
            foreach (var filter in EnumerateGroup(child)) yield return filter;
    }
}
