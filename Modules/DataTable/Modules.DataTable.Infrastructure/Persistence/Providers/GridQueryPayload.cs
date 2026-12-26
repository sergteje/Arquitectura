using System.Text.Json;
using Modules.DataTable.Contracts;

namespace Modules.DataTable.Infrastructure.Persistence.Providers;

/// <summary>Shared canonical parameterized filter program used by both SQL grid providers.</summary>
internal static class GridQueryPayload
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static string SerializeFilters(DataTableQueryRequestDto request)
    {
        if (request.FilterGroup is not { } group)
        {
            return JsonSerializer.Serialize(request.Filters, JsonOptions);
        }

        const int and = -1;
        const int or = -2;
        var filters = new List<DataTableFilterDto>();
        var program = new List<int>();

        void AddRule(DataTableFilterDto rule)
        {
            program.Add(filters.Count);
            filters.Add(rule);
        }

        void AddGroup(DataTableFilterGroupDto node)
        {
            var start = program.Count;
            var operation = node.Operator == "and" ? and : or;
            foreach (var rule in node.Filters)
            {
                var appendOperator = program.Count > start;
                AddRule(rule);
                if (appendOperator)
                {
                    program.Add(operation);
                }
            }

            foreach (var child in node.Groups)
            {
                var appendOperator = program.Count > start;
                AddGroup(child);
                if (appendOperator)
                {
                    program.Add(operation);
                }
            }
        }

        AddGroup(group);
        foreach (var filter in request.Filters)
        {
            AddRule(filter);
            program.Add(and);
        }

        return JsonSerializer.Serialize(new { Filters = filters, Program = program }, JsonOptions);
    }

}
