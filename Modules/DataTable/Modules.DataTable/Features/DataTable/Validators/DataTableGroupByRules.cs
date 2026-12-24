using Modules.DataTable.Contracts;

namespace Modules.DataTable.Features.DataTable.Validators;

/// <summary>Shared element validation for ordered grouping column lists.</summary>
internal static class DataTableGroupByRules
{
    public const string RequiredMessage = "GroupBy column is required";

    public static string MaxLengthMessage =>
        $"GroupBy column must be at most {DataTableLimits.MaxGroupByColumnLength} characters";

    public static void Validate(
        IReadOnlyList<string>? groupBy,
        string propertyPath,
        Action<string, string, string> addFailure)
    {
        if (groupBy is null)
        {
            return;
        }

        for (var index = 0; index < groupBy.Count; index += 1)
        {
            var item = groupBy[index];
            if (string.IsNullOrWhiteSpace(item))
            {
                addFailure(RequiredMessage, "Contract.NotEmpty", $"{propertyPath}[{index}]");
            }
            else if (item.Length > DataTableLimits.MaxGroupByColumnLength)
            {
                addFailure(MaxLengthMessage, "Contract.MaximumLength", $"{propertyPath}[{index}]");
            }
        }
    }
}
