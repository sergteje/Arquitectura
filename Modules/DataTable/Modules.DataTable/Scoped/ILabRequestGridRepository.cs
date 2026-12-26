using Modules.DataTable.Contracts;
using ResulTus;
using Modules.DataTable.Persistence;

namespace Modules.DataTable.Scoped;

public sealed record LabRequestGridDefinition(LabRequestGridAccess Access, DataTableDefinitionDto Definition);

public enum GridPreferenceOperation { Get, Save, Delete }
public enum GridViewOperation { List, Get, Create, Update, Delete, Default }

/// <summary>Scoped settings require the exact current access class, unlike immutable export demands.</summary>
public interface ILabRequestGridRepository
{
    Task<Result<LabRequestGridDefinition>> GetDefinitionAsync(long organizationId, int actorUserId,
        LabRequestGridAccessMask? required, CancellationToken token);

    Task<Result<DataTablePreferencesResponseDto>> PreferencesAsync(LabRequestGridAccess access, GridPreferenceOperation operation,
        SaveDataTablePreferencesRequestDto? request, CancellationToken token);

    Task<Result<DataTableExportResponseDto>> CreateExportAsync(LabRequestGridAccess access,ExportRequestPayload payload,CancellationToken token);
    Task<Result<ExportRequestRecord>> GetExportAsync(long organizationId,int actorUserId,Guid requestId,CancellationToken token);
    // Only the durable worker may resolve a record without a current grant. Every page and completion reauthorize.
    Task<Result<ExportRequestRecord>> ResolveWorkerExportAsync(int actorUserId,Guid requestId,CancellationToken token);

    Task<Result<List<DataTableViewDto>>> ViewsAsync(LabRequestGridAccess access, GridViewOperation operation,
        int? id, SaveDataTableViewRequestDto? request, CancellationToken token);
}
