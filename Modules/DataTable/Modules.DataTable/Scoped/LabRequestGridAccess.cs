using BuildingBlocks.Abstractions.Pagination;
using Modules.DataTable.Contracts;
using ResulTus;

namespace Modules.DataTable.Scoped;

/// <summary>Required scope carried with a grid request/export. It is not a reusable authorization grant.</summary>
[Flags]
public enum LabRequestGridAccessMask : byte
{
    None = 0,
    OwnRows = 1,
    AllRows = 2,
    Notes = 4,
}

public sealed record LabRequestGridAccess(long OrganizationId, int ActorUserId, LabRequestGridAccessMask Required)
{
    public bool CanReadNotes => (Required & LabRequestGridAccessMask.Notes) != 0;
    public bool CanReadAllRows => (Required & LabRequestGridAccessMask.AllRows) != 0;
}

public static class LabRequestGridPolicy
{
    public const string TableKey = "LabRequests";
    private static readonly HashSet<string> CommonColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Subject", "State", "CreatedAt", "UpdatedAt", "LineCount"
    };

    public static bool IsValid(LabRequestGridAccessMask mask) => mask is LabRequestGridAccessMask.OwnRows
        or LabRequestGridAccessMask.AllRows
        or (LabRequestGridAccessMask.OwnRows | LabRequestGridAccessMask.Notes)
        or (LabRequestGridAccessMask.AllRows | LabRequestGridAccessMask.Notes);

    public static bool Covers(LabRequestGridAccessMask current, LabRequestGridAccessMask required)
    {
        if (!IsValid(current) || !IsValid(required)) return false;
        if ((required & LabRequestGridAccessMask.Notes) != 0 && (current & LabRequestGridAccessMask.Notes) == 0) return false;
        return (required & LabRequestGridAccessMask.AllRows) == 0 || (current & LabRequestGridAccessMask.AllRows) != 0;
    }

    public static bool IsColumnAllowed(LabRequestGridAccessMask mask, string key) =>
        IsValid(mask) && (CommonColumns.Contains(key)
            || ((mask & LabRequestGridAccessMask.Notes) != 0 && string.Equals(key, "Notes", StringComparison.OrdinalIgnoreCase)));
}

/// <summary>Provider explicitly requires a trusted organization/actor demand and rechecks it in SQL.</summary>
public interface ILabRequestGridProvider
{
    Task<Result<PaginatedResponse<Dictionary<string, object>>>> ExecuteAsync(
        LabRequestGridAccess access, DataTableQueryRequestDto request, DataTableDefinitionDto definition, CancellationToken token);
}
